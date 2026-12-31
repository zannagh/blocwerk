// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.OwnRunners;
using Blocwerk.Core.Recognition;
using Blocwerk.Core.Recognition.Remote;
using Blocwerk.Core.Tests.Gyms;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests;

/// <summary>"Only my own runners": nobody else gets the wall's photos, and the server does not look at them either.</summary>
public class OwnRunnersOnlyTests
{
    [Theory]
    [InlineData(RecognitionLane.Interactive)]
    [InlineData(RecognitionLane.Background)]
    public async Task NobodyElsesRunner_TakesTheWallsJobs_HoweverLongTheyWait(RecognitionLane lane)
    {
        using var h = new WallTestHarness();
        using var f = await RecognitionFixture.CreateAsync(h);
        var pod = InstanceProcesses.Process(await InstanceProcesses.RunnerAsync(f), "pod");
        var own = await f.RunnerAsync("own");
        await OnAsync(h);
        await f.EnqueueAsync(lane);

        f.Clock.Advance(TimeSpan.FromHours(3));
        await f.Runners.MarkOnlineAsync(pod, f.Clock.GetUtcNow());

        Assert.Null(await f.Queue.TryClaimAsync(pod, CancellationToken.None));
        Assert.NotNull(await f.Queue.TryClaimAsync(own, CancellationToken.None));
    }

    [Fact]
    public async Task TheGymsSwitch_CoversItsSections()
    {
        using var h = new WallTestHarness();
        using var f = await RecognitionFixture.CreateAsync(h);
        var runner = await f.RunnerAsync("gym", walls: [await f.Runners.AddWallAsync("another")]);
        var (gym, section) = await OwnRunnerFirstTests.GymSectionAsync(h, runner);
        await using (var db = h.CreateContext())
        {
            Assert.False(OwnRunnersOnlyWalls.In(db).Any(id => id == section));
            await db.Gyms.IgnoreQueryFilters().Where(g => g.Id == gym).ExecuteUpdateAsync(s => s.SetProperty(g => g.OnlyOwnRunners, true));
            Assert.True(OwnRunnersOnlyWalls.In(db).Any(id => id == section));
        }

        var status = await f.Runners.Queue.OwnRunnersStatusAsync(section, CancellationToken.None);
        Assert.True(status is { ByGym: true, ByWall: false, Waiting: false });
    }

    [Fact]
    public async Task AnOwnRunnerThatGoesAwayMidJob_LeavesTheJobWaiting_AndTheCallWithIt()
    {
        using var h = new WallTestHarness();
        using var f = await FakeRecognitionClaimant.FixtureAsync(h, RecognitionMode.InProcess);
        var own = await f.RunnerAsync("own");
        await OnAsync(h);
        var caller = new RecognitionCaller(f.Queue, NullLogger<RecognitionCaller>.Instance) { BackgroundSlice = TimeSpan.FromMilliseconds(50) };
        using var wall = RecognitionWallScope.Begin(h.WallId);
        using var stop = new CancellationTokenSource();

        var call = caller.RunAsync(
            RecognitionKinds.Markers, RecognitionLane.Background, null, [RecognitionParts.Request(new { })], null,
            _ => "from the runner", stop.Token);
        var job = Assert.Single(await FakeRecognitionClaimant.QueuedAsync(f, call: call));
        Assert.NotNull(await f.Queue.TryClaimAsync(own, CancellationToken.None));
        f.Clock.Advance(TimeSpan.FromMinutes(30));
        Assert.Equal(1, await f.Queue.SweepAsync(CancellationToken.None));
        await Task.Delay(500);

        Assert.False(call.IsCompleted);
        Assert.Equal(GpuJobStatus.Queued, (await f.RowAsync(job.Id)).Status);
        Assert.True((await f.Runners.Queue.OwnRunnersStatusAsync(h.WallId, CancellationToken.None)).Waiting);
        await stop.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call);
    }

    [Fact]
    public async Task WithNoRunnerAtAll_TheWorkIsQueued_NotDoneInTheApp()
    {
        using var h = new WallTestHarness();
        using var f = await FakeRecognitionClaimant.FixtureAsync(h, RecognitionMode.InProcess);
        await OnAsync(h);

        using var wall = RecognitionWallScope.Begin(h.WallId);
        Assert.True(await FakeRecognitionClaimant.Caller(f).QueuesAsync(RecognitionKinds.DetectHolds, CancellationToken.None));
    }

    [Fact]
    public async Task TheGuard_RefusesTheServersOwnDetector_ForThatWallOnly()
    {
        using var h = new WallTestHarness();
        using var f = await RecognitionFixture.CreateAsync(h);
        var other = Guid.NewGuid();
        var gate = new OwnRunnersOnlyGate(h.RootContextFactory);
        await OnAsync(h);
        var inner = new CountingHoldDetection();
        var guarded = new GuardedHoldDetection(inner, gate);

        using (RecognitionWallScope.Begin(h.WallId))
        {
            await Assert.ThrowsAsync<OwnRunnersOnlyException>(() => guarded.DetectHoldsAsync([1]));
        }

        using (RecognitionWallScope.Begin(other))
        {
            await guarded.DetectHoldsAsync([1]);
        }

        Assert.Equal(1, inner.Calls);
    }

    [Fact]
    public async Task OnlyAnAdminOfTheGym_SetsItsSwitch_WithAnEntry()
    {
        using var h = new WallTestHarness();
        using var f = await RecognitionFixture.CreateAsync(h);
        var runner = await f.RunnerAsync("gym", walls: [await f.Runners.AddWallAsync("another")]);
        var (gym, _) = await OwnRunnerFirstTests.GymSectionAsync(h, runner);
        var stranger = await JobPriorityOrderTests.AddUserAsync(h, IdentityRole.User, null);
        await using var db = h.CreateContext();

        await Assert.ThrowsAnyAsync<Exception>(
            async () => await GymKit.ServiceAs(h, await db.Users.SingleAsync(u => u.Id == stranger)).SetOnlyOwnRunnersAsync(gym, true));
        await GymKit.ServiceAs(h, h.Owner).SetOnlyOwnRunnersAsync(gym, true);

        Assert.True(await db.Gyms.IgnoreQueryFilters().Where(g => g.Id == gym).Select(g => g.OnlyOwnRunners).SingleAsync());
        Assert.Single(db.GymLog.Where(l => l.Type == GymLogType.OnlyOwnRunnersOn));
    }

    private static async Task OnAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        await db.Walls.IgnoreQueryFilters().Where(w => w.Id == h.WallId).ExecuteUpdateAsync(s => s.SetProperty(w => w.OnlyOwnRunners, true));
    }
}
