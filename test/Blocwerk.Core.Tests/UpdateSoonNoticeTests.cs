// <copyright file="UpdateSoonNoticeTests.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Web.HealthChecks;
using Blocwerk.Web.Maintenance;
using Blocwerk.Web.State;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace Blocwerk.Core.Tests;

/// <summary>
/// "Blocwerk is updating soon": the deploy raises it while open editors hold the busy gate; three minutes after the
/// first notice each page saves its editors, and an editor whose save kept its state stops holding the gate.
/// </summary>
public class UpdateSoonNoticeTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 7, 15, 45, 0, TimeSpan.Zero);

    [Fact]
    public void TheFirstNoticeFixesTheSaveTime_AndLaterPollsDoNotMoveIt()
    {
        var clock = new MutableTestClock(Start);
        var notice = new UpdateSoonNotice(clock);
        var raised = new List<UpdateSoon>();
        notice.Raised += raised.Add;

        var first = notice.Raise();
        clock.Advance(TimeSpan.FromMinutes(1));
        var again = notice.Raise();

        Assert.Equal(Start + TimeSpan.FromMinutes(3), first.SaveAt);
        Assert.Equal(first.SaveAt, again.SaveAt);
        Assert.Equal(120, notice.SaveInSeconds());
        Assert.Single(raised);
        Assert.False(notice.SaveDue);

        clock.Advance(TimeSpan.FromMinutes(2));
        Assert.True(notice.SaveDue);
        Assert.Equal(0, notice.SaveInSeconds());
    }

    [Fact]
    public void ANoticeTheDeployStopsRaisingDrops_AndTheNextOneStartsOver()
    {
        var clock = new MutableTestClock(Start);
        var notice = new UpdateSoonNotice(clock);
        notice.Raise();

        clock.Advance(UpdateSoonNotice.Lifetime);
        Assert.Null(notice.Current);
        Assert.Null(notice.SaveInSeconds());
        Assert.False(notice.SaveDue);

        var next = notice.Raise();
        Assert.Equal(clock.GetUtcNow() + UpdateSoonNotice.SaveAfter, next.SaveAt);
    }

    /// <summary>The save reported its state kept: once due, that editor's lease no longer holds the deploy.</summary>
    [Theory]
    [InlineData(EditFlushOutcome.SavedOnServer)]
    [InlineData(EditFlushOutcome.KeptOnDevice)]
    [InlineData(EditFlushOutcome.NothingToSave)]
    public async Task AnEditorWhoseSaveKeptItsState_StopsHoldingTheGate_OnceTheSaveIsDue(EditFlushOutcome outcome)
    {
        using var world = new GateWorld();
        world.OpenEditorWithSave(outcome);

        await world.SaveAsync();
        Assert.Equal(HealthStatus.Degraded, await world.GateAsync());

        world.Clock.Advance(UpdateSoonNotice.SaveAfter);
        Assert.Equal(HealthStatus.Healthy, await world.GateAsync());
    }

    [Fact]
    public async Task AnEditorWhoseSaveFailed_KeepsHoldingTheGate_AfterTheSaveTime()
    {
        using var world = new GateWorld();
        world.OpenEditorWithSave(EditFlushOutcome.NotSaved);

        world.Clock.Advance(UpdateSoonNotice.SaveAfter);
        await world.SaveAsync();

        Assert.Equal(HealthStatus.Degraded, await world.GateAsync());
    }

    /// <summary>A lease no save handler names (the big wall update) is never released early.</summary>
    [Fact]
    public async Task AnEditorWithoutASaveHandler_KeepsHoldingTheGate_AfterTheSaveTime()
    {
        using var world = new GateWorld();
        world.Activity.BeginWallEdit(Guid.NewGuid(), userId: null, world.Now);
        world.Activity.RecordActivity(world.Now);
        world.OpenEditorWithSave(EditFlushOutcome.SavedOnServer);

        world.Clock.Advance(UpdateSoonNotice.SaveAfter);
        await world.SaveAsync();

        Assert.Equal(HealthStatus.Degraded, await world.GateAsync());
    }

    [Fact]
    public async Task AnEditAfterTheSave_MakesTheLeaseHoldAgain_UntilTheNextSaveReports()
    {
        using var world = new GateWorld();
        world.OpenEditorWithSave(EditFlushOutcome.SavedOnServer);
        world.Clock.Advance(UpdateSoonNotice.SaveAfter);
        await world.SaveAsync();
        Assert.Equal(HealthStatus.Healthy, await world.GateAsync());

        world.Activity.RecordActivity(DateTimeOffset.UtcNow);
        Assert.Equal(HealthStatus.Degraded, await world.GateAsync());

        await world.SaveAsync();
        Assert.Equal(HealthStatus.Healthy, await world.GateAsync());
    }

    [Fact]
    public async Task AnEditDuringTheSave_KeepsTheLeaseHolding()
    {
        using var world = new GateWorld();
        world.OpenEditorWithSave(() =>
        {
            world.Activity.RecordActivity(DateTimeOffset.UtcNow);
            return Task.FromResult(EditFlushOutcome.SavedOnServer);
        });
        world.Clock.Advance(UpdateSoonNotice.SaveAfter);

        await world.SaveAsync();

        Assert.Equal(HealthStatus.Degraded, await world.GateAsync());
    }

    /// <summary>
    /// The pre-save input count comes from the registry, not the lease's own copy: a copy left one behind (a heartbeat
    /// racing an input) must not refuse every later mark for that editor.
    /// </summary>
    [Fact]
    public async Task ALeaseCopyBehindTheRegistry_DoesNotRefuseTheMark()
    {
        using var world = new GateWorld();
        var lease = world.OpenEditorWithSave(EditFlushOutcome.SavedOnServer);
        var id = Assert.IsType<CircuitEditLease>(lease).LeaseId!.Value;
        Assert.True(world.Registry.Apply(id, e => e with { Inputs = e.Inputs + 1 }));
        world.Clock.Advance(UpdateSoonNotice.SaveAfter);

        await world.SaveAsync();

        Assert.Equal(HealthStatus.Healthy, await world.GateAsync());
    }

    /// <summary>The mark lives only in the registry: a heartbeat keeps it, a restore after the entry expired never brings it back.</summary>
    [Fact]
    public async Task ALeaseRestoredAfterItsEntryExpired_ComesBackWithoutTheMark()
    {
        using var world = new GateWorld();
        world.OpenEditorWithSave(EditFlushOutcome.SavedOnServer);
        world.Clock.Advance(UpdateSoonNotice.SaveAfter);
        await world.SaveAsync();

        world.Activity.Touch(world.Now);
        Assert.NotNull(Assert.Single(world.Registry.Snapshot(world.Now)).SavedForNotice);

        var later = world.Now + EditActivityPolicy.LeaseTimeToLive + TimeSpan.FromSeconds(1);
        Assert.Equal(1, world.Activity.Resume(later));
        var restored = Assert.Single(world.Registry.Snapshot(later));
        Assert.Null(restored.SavedForNotice);
    }

    /// <summary>A save for an earlier notice never releases the lease at the next one (here the circuit is down, so no new save).</summary>
    [Fact]
    public async Task ASaveForAPreviousNotice_DoesNotReleaseTheLeaseAtTheNextOne()
    {
        using var world = new GateWorld();
        world.OpenEditorWithSave(EditFlushOutcome.SavedOnServer);
        world.Clock.Advance(UpdateSoonNotice.SaveAfter);
        await world.SaveAsync();
        Assert.Equal(HealthStatus.Healthy, await world.GateAsync());

        world.Clock.Advance(UpdateSoonNotice.Lifetime);
        world.Notice.Raise();
        world.Clock.Advance(UpdateSoonNotice.SaveAfter);

        Assert.Equal(HealthStatus.Degraded, await world.GateAsync());
    }

    [Fact]
    public async Task TheDeploysPreDeployFlush_ClearsTheMarks()
    {
        using var world = new GateWorld();
        world.OpenEditorWithSave(EditFlushOutcome.SavedOnServer);
        world.Clock.Advance(UpdateSoonNotice.SaveAfter);
        await world.SaveAsync();
        Assert.Equal(HealthStatus.Healthy, await world.GateAsync());

        await world.DeployFlushAsync();

        Assert.Equal(HealthStatus.Degraded, await world.GateAsync());
    }

    [Fact]
    public async Task BackgroundWorkStillHoldsTheGate_AfterTheEditorsSaved()
    {
        using var world = new GateWorld();
        world.OpenEditorWithSave(EditFlushOutcome.SavedOnServer);
        world.Clock.Advance(UpdateSoonNotice.SaveAfter);
        await world.SaveAsync();

        using var job = world.Registry.Acquire(EditKind.Maintenance, null, null);
        Assert.Equal(HealthStatus.Degraded, await world.GateAsync());
    }

    [Fact]
    public async Task TheBusyEta_DropsAnEditorOnlyOnceItSaved()
    {
        using var world = new GateWorld();
        world.OpenEditorWithSave(EditFlushOutcome.SavedOnServer);
        var board = new DeployBusyEtaBoard();
        var options = Options.Create(world.Options);

        Assert.True(BusyEta.SecondsLeft(board, world.Registry, options, world.Now, world.Notice) > 3600);

        world.Clock.Advance(UpdateSoonNotice.SaveAfter);
        await world.SaveAsync();
        Assert.Equal(0, BusyEta.SecondsLeft(board, world.Registry, options, world.Now, world.Notice));
    }

    [Fact]
    public void TheNotice_IsRaisedOnlyWhileEditorsHoldTheGate_AndBackgroundWorkIsDoneOrAboutToBe()
    {
        var now = Start;
        var options = new EditPresenceOptions { CutoffTimeZone = "UTC", CutoffTimeOfDay = TimeSpan.FromHours(23) };
        var editor = new EditActivityEntry(EditKind.BoulderCreate, Guid.NewGuid(), null, now, now, now);
        var job = new EditActivityEntry(EditKind.Maintenance, null, null, now, now, now);

        Assert.NotNull(UpdateSoonPolicy.WhyNot([], now, options, 0));
        Assert.NotNull(UpdateSoonPolicy.WhyNot([job], now, options, 60));
        Assert.Null(UpdateSoonPolicy.WhyNot([editor], now, options, 0));
        Assert.NotNull(UpdateSoonPolicy.WhyNot([editor, job], now, options, 0));
        Assert.NotNull(UpdateSoonPolicy.WhyNot([editor, job], now, options, 3 * 3600));
        Assert.Null(UpdateSoonPolicy.WhyNot([editor, job], now, options, 240));
    }

    /// <summary>One open editor with a save handler, the gate's health check and the notice, all on the real clock.</summary>
    private sealed class GateWorld : IDisposable
    {
        public GateWorld()
        {
            Now = DateTimeOffset.UtcNow;
            Options = EditDeployGatePresenceTests.WithCutoffFarFrom(Now);
            Clock = new MutableTestClock(Now);
            Notice = new UpdateSoonNotice(Clock);
            Activity = new CircuitEditActivity(Registry);
            Flush = new CircuitEditFlush(Hub, registry: Registry);
            Notice.Raise();
        }

        public DateTimeOffset Now { get; }

        public EditPresenceOptions Options { get; }

        public MutableTestClock Clock { get; }

        public UpdateSoonNotice Notice { get; }

        public EditActivityRegistry Registry { get; } = new();

        public EditFlushHub Hub { get; } = new(NullLogger<EditFlushHub>.Instance);

        public CircuitEditActivity Activity { get; }

        public CircuitEditFlush Flush { get; }

        public IDisposable OpenEditorWithSave(EditFlushOutcome outcome) => OpenEditorWithSave(() => Task.FromResult(outcome));

        public IDisposable OpenEditorWithSave(Func<Task<EditFlushOutcome>> save)
        {
            var lease = Activity.BeginBoulderCreate(Guid.NewGuid(), userId: null, Now);
            Activity.RecordActivity(Now);
            Flush.Register(f => f(), save, () => new EditFlushTarget("test", null, null), () => lease);
            return lease;
        }

        /// <summary>The page's "updating soon" save, for the live notice (MaintenanceWatcher.SaveNow).</summary>
        public Task SaveAsync() => Flush.RunAsync(Notice.Current?.NoticedAt);

        /// <summary>The deploy's pre-deploy flush (POST flush-edits).</summary>
        public Task DeployFlushAsync() => Hub.FlushAsync(TimeSpan.FromSeconds(30));

        public async Task<HealthStatus> GateAsync() =>
            (await new BusyHealthCheck(Registry, Microsoft.Extensions.Options.Options.Create(Options), Notice)
                .CheckHealthAsync(new HealthCheckContext())).Status;

        public void Dispose()
        {
            Flush.Dispose();
            Activity.Dispose();
        }
    }
}
