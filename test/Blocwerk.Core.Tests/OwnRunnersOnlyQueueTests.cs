// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.OwnRunners;
using Blocwerk.Core.Recognition;
using Blocwerk.Core.Recognition.Remote;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests;

/// <summary>What waits in the queue for a wall with the switch, and what happens to it.</summary>
public class OwnRunnersOnlyQueueTests
{
    [Fact]
    public async Task SwitchedOff_AJobThatWaitsForDays_GetsTheUsualDeadlineAgain()
    {
        using var h = new WallTestHarness();
        using var f = await RecognitionFixture.CreateAsync(h);
        var job = await f.EnqueueAsync(RecognitionLane.Interactive);
        await using (var db = h.CreateContext())
        {
            var far = f.Clock.GetUtcNow() + TimeSpan.FromDays(7);
            await db.RecognitionJobs.Where(j => j.Id == job.Id).ExecuteUpdateAsync(s => s.SetProperty(j => j.LeaseExpiresAt, far));
        }

        await f.Queue.SweepAsync(CancellationToken.None);

        var deadline = (await f.RowAsync(job.Id)).LeaseExpiresAt;
        Assert.True(deadline < f.Clock.GetUtcNow() + TimeSpan.FromHours(1), $"still waits until {deadline}");
    }

    [Fact]
    public async Task AWallWithoutTheSwitch_KeepsALongerWaitThanUsual()
    {
        using var h = new WallTestHarness();
        using var f = await RecognitionFixture.CreateAsync(h);
        var job = await f.EnqueueAsync(RecognitionLane.Interactive);
        var longer = f.Clock.GetUtcNow() + TimeSpan.FromMinutes(10);
        await using (var db = h.CreateContext())
        {
            await db.RecognitionJobs.Where(j => j.Id == job.Id).ExecuteUpdateAsync(s => s.SetProperty(j => j.LeaseExpiresAt, longer));
        }

        await f.Queue.SweepAsync(CancellationToken.None);

        Assert.Equal(longer, (await f.RowAsync(job.Id)).LeaseExpiresAt);
    }

    [Fact]
    public async Task AnOwnRunnerThatCannotDoTheJob_DoesNotEndTheWaiting()
    {
        using var h = new WallTestHarness();
        using var f = await RecognitionFixture.CreateAsync(h);
        await f.RunnerAsync("gpu only", capabilities: "splat");
        await f.EnqueueAsync(RecognitionLane.Interactive);
        await OwnOnlySwitch.SetAsync(h, h.WallId);

        var status = await f.Runners.Queue.OwnRunnersStatusAsync(h.WallId, CancellationToken.None);

        Assert.True(status.Waiting);
    }

    [Fact]
    public async Task TheServersRunner_AttachingAgain_DoesNotGetItsJobBack()
    {
        using var h = new WallTestHarness();
        using var f = await RecognitionFixture.CreateAsync(h);
        var row = await InstanceProcesses.RunnerAsync(f);
        var (a, b) = (InstanceProcesses.Process(row, "process-a"), InstanceProcesses.Process(row, "process-b"));
        var queued = await f.EnqueueAsync(RecognitionLane.Interactive);
        await f.Queue.TryClaimAsync(a, CancellationToken.None);
        await OwnOnlySwitch.SetAsync(h, h.WallId);
        f.Clock.Advance(TimeSpan.FromSeconds(16));

        var (taken, _) = await f.Queue.ClaimOrReattachAsync(b, CancellationToken.None);

        Assert.Null(taken);
        Assert.NotEqual(GpuJobStatus.Claimed, (await f.RowAsync(queued.Id)).Status);
    }

    [Fact]
    public void ServerWorkWithoutAWallInScope_IsRefusedHere()
    {
        using var h = new WallTestHarness();
        var gate = new OwnRunnersOnlyGate(h.RootContextFactory);
        Assert.Null(RecognitionWallScope.Current);

        Assert.ThrowsAny<InvalidOperationException>(gate.EnsureServerMayInScope);
    }
}
