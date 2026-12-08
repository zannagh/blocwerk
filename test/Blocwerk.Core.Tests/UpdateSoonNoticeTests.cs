// <copyright file="UpdateSoonNoticeTests.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Web.HealthChecks;
using Blocwerk.Web.Maintenance;
using Blocwerk.Web.State;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;
using Xunit;

namespace Blocwerk.Core.Tests;

/// <summary>
/// "Blocwerk is updating soon": the deploy raises it while the busy gate holds it back; three minutes after the first
/// notice open edits save themselves and stop holding the gate, so the deploy goes ahead.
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

    [Fact]
    public async Task OnceTheSaveTimeHasCome_AnOpenEditorNoLongerHoldsTheGate_ButBackgroundWorkStillDoes()
    {
        var now = DateTimeOffset.UtcNow;
        var registry = new EditActivityRegistry();
        var options = EditDeployGatePresenceTests.WithCutoffFarFrom(now);
        var activity = new CircuitEditActivity(registry);
        activity.BeginWallEdit(Guid.NewGuid(), userId: null, now);
        activity.RecordActivity(now);

        var clock = new MutableTestClock(now);
        var notice = new UpdateSoonNotice(clock);
        var check = new BusyHealthCheck(registry, Options.Create(options), notice);

        notice.Raise();
        Assert.Equal(HealthStatus.Degraded, (await check.CheckHealthAsync(new HealthCheckContext())).Status);

        clock.Advance(UpdateSoonNotice.SaveAfter);
        var released = await check.CheckHealthAsync(new HealthCheckContext());
        Assert.Equal(HealthStatus.Healthy, released.Status);
        Assert.True((bool)released.Data["editsReleasedForUpdate"]);

        using var job = registry.Acquire(EditKind.Maintenance, null, null);
        Assert.Equal(HealthStatus.Degraded, (await check.CheckHealthAsync(new HealthCheckContext())).Status);
    }

    [Fact]
    public void WhileAnUpdateIsNoticed_TheBusyEtaIsTheSaveTime_NotTheEditorsCutoff()
    {
        var now = DateTimeOffset.UtcNow;
        var registry = new EditActivityRegistry();
        var options = Options.Create(EditDeployGatePresenceTests.WithCutoffFarFrom(now));
        var activity = new CircuitEditActivity(registry);
        activity.BeginWallEdit(Guid.NewGuid(), userId: null, now);
        activity.RecordActivity(now);
        var board = new DeployBusyEtaBoard();
        var notice = new UpdateSoonNotice(new MutableTestClock(now));

        Assert.True(BusyEta.SecondsLeft(board, registry, options, now, notice) > 3600);

        notice.Raise();
        Assert.Equal(180, BusyEta.SecondsLeft(board, registry, options, now, notice));
    }
}
