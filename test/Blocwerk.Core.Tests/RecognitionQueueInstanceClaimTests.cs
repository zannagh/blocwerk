// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Recognition;
using Blocwerk.Core.Runners;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests;

/// <summary>
/// The instance runner's processes share one row but hold one claim each (per claim token); any other runner, and an instance
/// process without a token, holds one per row. A process that holds nothing takes over only a silent job, never a live sibling's.
/// </summary>
public class RecognitionQueueInstanceClaimTests
{
    [Fact]
    public async Task InstanceRunner_TwoTokens_HoldTwoJobsAtOnce()
    {
        using var h = new WallTestHarness();
        using var f = await RecognitionFixture.CreateAsync(h);
        var row = await InstanceProcesses.RunnerAsync(f);
        var (a, b) = (InstanceProcesses.Process(row, "process-a"), InstanceProcesses.Process(row, "process-b"));
        var claimants = f.UseClaimants();
        claimants.Seen(a);
        claimants.Seen(b);
        await f.EnqueueAsync(RecognitionLane.Interactive);
        await f.EnqueueAsync(RecognitionLane.Interactive);
        await f.EnqueueAsync(RecognitionLane.Interactive);

        var first = await f.Queue.TryClaimAsync(a, CancellationToken.None);
        var second = await f.Queue.TryClaimAsync(b, CancellationToken.None);

        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal(("process-a", "process-b"), (first.ClaimToken, second.ClaimToken));
        Assert.Null(await f.Queue.TryClaimAsync(a, CancellationToken.None));
        Assert.Null(await f.Queue.TryClaimAsync(b, CancellationToken.None));
    }

    [Fact]
    public async Task InstanceRunner_OneToken_HoldsOneJob()
    {
        using var h = new WallTestHarness();
        using var f = await RecognitionFixture.CreateAsync(h);
        var a = InstanceProcesses.Process(await InstanceProcesses.RunnerAsync(f), "process-a");
        await f.EnqueueAsync(RecognitionLane.Interactive);
        await f.EnqueueAsync(RecognitionLane.Interactive);

        Assert.NotNull(await f.Queue.TryClaimAsync(a, CancellationToken.None));
        Assert.Null(await f.Queue.TryClaimAsync(a, CancellationToken.None));
    }

    [Fact]
    public async Task InstanceRunner_WithoutAToken_HoldsOneJobPerRow()
    {
        using var h = new WallTestHarness();
        using var f = await RecognitionFixture.CreateAsync(h);
        var row = await InstanceProcesses.RunnerAsync(f);
        await f.EnqueueAsync(RecognitionLane.Interactive);
        await f.EnqueueAsync(RecognitionLane.Interactive);

        Assert.NotNull(await f.Queue.TryClaimAsync(InstanceProcesses.Process(row, null), CancellationToken.None));
        Assert.Null(await f.Queue.TryClaimAsync(InstanceProcesses.Process(row, null), CancellationToken.None));
    }

    [Fact]
    public async Task OwnedRunner_KeepsOneJobAcrossTokens()
    {
        using var h = new WallTestHarness();
        using var f = await RecognitionFixture.CreateAsync(h);
        var owned = await f.RunnerAsync("owned");
        Assert.Equal(RunnerScope.Owned, owned.Scope);
        await f.EnqueueAsync(RecognitionLane.Interactive);
        await f.EnqueueAsync(RecognitionLane.Interactive);

        Assert.NotNull(await f.Queue.TryClaimAsync(InstanceProcesses.Process(owned, "process-a"), CancellationToken.None));
        Assert.Null(await f.Queue.TryClaimAsync(InstanceProcesses.Process(owned, "process-b"), CancellationToken.None));
    }

    [Fact]
    public async Task NewProcess_TakesOverAJob_OnlyOnceItIsSilent()
    {
        using var h = new WallTestHarness();
        using var f = await RecognitionFixture.CreateAsync(h);
        var row = await InstanceProcesses.RunnerAsync(f);
        var (a, b) = (InstanceProcesses.Process(row, "process-a"), InstanceProcesses.Process(row, "process-b"));
        var queued = await f.EnqueueAsync(RecognitionLane.Interactive);
        await f.Queue.TryClaimAsync(a, CancellationToken.None);

        // The sibling is alive (10 s into a 30 s lease): its job is not taken, and nothing else is queued.
        f.Clock.Advance(TimeSpan.FromSeconds(10));
        var (live, liveReattached) = await f.Queue.ClaimOrReattachAsync(b, CancellationToken.None);
        Assert.False(liveReattached);
        Assert.Null(live);
        Assert.Equal("process-a", (await f.RowAsync(queued.Id)).ClaimToken);

        // Silent for half its lease: the process holding nothing takes it, and the old process is refused from then on.
        f.Clock.Advance(TimeSpan.FromSeconds(6));
        var (taken, reattached) = await f.Queue.ClaimOrReattachAsync(b, CancellationToken.None);
        Assert.True(reattached);
        Assert.Equal((queued.Id, "process-b"), (taken!.Id, taken.ClaimToken));
        Assert.Equal(RunnerJobOutcome.NotYours, (await f.Queue.FindClaimedAsync(a, queued.Id, CancellationToken.None)).Outcome);
    }

    [Fact]
    public async Task ARestartedProcess_WaitsForItsPredecessorsJob_EvenWithinAThirdOfTheLease_ThenGetsItBack()
    {
        using var h = new WallTestHarness();
        using var f = await RecognitionFixture.CreateAsync(h);
        var row = await InstanceProcesses.RunnerAsync(f);
        var claimants = f.UseClaimants();
        var old = InstanceProcesses.Process(row, "process-a");
        var queued = await f.EnqueueAsync(RecognitionLane.Interactive);
        await f.EnqueueAsync(RecognitionLane.Interactive);
        claimants.Seen(old);
        await f.Queue.TryClaimAsync(old, CancellationToken.None);
        var restarted = InstanceProcesses.Process(row, "process-a2");

        // 5 s on, the old process is gone and its job is not silent yet: the newcomer takes nothing meanwhile, as with a single replica.
        f.Clock.Advance(TimeSpan.FromSeconds(5));
        claimants.Seen(restarted);
        var (waiting, reattachedEarly) = await f.Queue.ClaimOrReattachAsync(restarted, CancellationToken.None);
        Assert.Null(waiting);
        Assert.False(reattachedEarly);

        f.Clock.Advance(TimeSpan.FromSeconds(11));
        claimants.Seen(restarted);
        var (job, reattached) = await f.Queue.ClaimOrReattachAsync(restarted, CancellationToken.None);

        Assert.True(reattached);
        Assert.Equal((queued.Id, "process-a2"), (job!.Id, job.ClaimToken));
    }

    [Fact]
    public async Task ANewProcess_NextToALiveSibling_StaysFreeToClaimNewWork()
    {
        using var h = new WallTestHarness();
        using var f = await RecognitionFixture.CreateAsync(h);
        var row = await InstanceProcesses.RunnerAsync(f);
        var claimants = f.UseClaimants();
        var (a, b) = (InstanceProcesses.Process(row, "process-a"), InstanceProcesses.Process(row, "process-b"));
        await f.EnqueueAsync(RecognitionLane.Interactive);
        var second = await f.EnqueueAsync(RecognitionLane.Interactive);
        claimants.Seen(a);
        await f.Queue.TryClaimAsync(a, CancellationToken.None);

        // The newcomer arrives 5 s later; the sibling heartbeats after that, so its job is not a dead predecessor's.
        f.Clock.Advance(TimeSpan.FromSeconds(5));
        claimants.Seen(b);
        f.Clock.Advance(TimeSpan.FromSeconds(1));
        claimants.Seen(a);

        Assert.Equal(second.Id, (await f.Queue.TryClaimAsync(b, CancellationToken.None))?.Id);
    }

    [Fact]
    public async Task ARestartedProcess_WithABackgroundJob_WaitsPastFortySeconds_ThenGetsItBack()
    {
        using var h = new WallTestHarness();
        using var f = await RecognitionFixture.CreateAsync(h);
        var row = await InstanceProcesses.RunnerAsync(f);
        var claimants = f.UseClaimants();
        var old = InstanceProcesses.Process(row, "process-a");
        var queued = await f.EnqueueAsync(RecognitionLane.Background);
        await f.EnqueueAsync(RecognitionLane.Background);
        claimants.Seen(old);
        await f.Queue.TryClaimAsync(old, CancellationToken.None);
        var restarted = InstanceProcesses.Process(row, "process-a2");

        // 50 s on, the 120 s lease is not half gone: the restarted process takes no new work, however long it has been known.
        f.Clock.Advance(TimeSpan.FromSeconds(50));
        claimants.Seen(restarted);
        Assert.Null(await f.Queue.TryClaimAsync(restarted, CancellationToken.None));

        f.Clock.Advance(TimeSpan.FromSeconds(11));
        claimants.Seen(restarted);
        var (job, reattached) = await f.Queue.ClaimOrReattachAsync(restarted, CancellationToken.None);

        Assert.True(reattached);
        Assert.Equal((queued.Id, "process-a2"), (job!.Id, job.ClaimToken));
    }

    [Fact]
    public async Task ASilentJob_IsTakenOverOnlyByASuccessor_NotByAnIdleSibling()
    {
        using var h = new WallTestHarness();
        using var f = await RecognitionFixture.CreateAsync(h);
        var row = await InstanceProcesses.RunnerAsync(f);
        var claimants = f.UseClaimants();
        var (a, sibling, successor) = (InstanceProcesses.Process(row, "process-a"), InstanceProcesses.Process(row, "process-b"), InstanceProcesses.Process(row, "process-c"));
        var queued = await f.EnqueueAsync(RecognitionLane.Interactive);
        claimants.Seen(a);
        claimants.Seen(sibling);
        await f.Queue.TryClaimAsync(a, CancellationToken.None);

        // Its heartbeats stopped 20 s ago (the web app was redeploying), but the process may be alive: the idle sibling leaves the job.
        f.Clock.Advance(TimeSpan.FromSeconds(20));
        claimants.Seen(sibling);
        Assert.Null(await f.Queue.TryClaimAsync(sibling, CancellationToken.None));
        Assert.Equal("process-a", (await f.RowAsync(queued.Id)).ClaimToken);

        // A process that started after the holder's last call is its successor.
        claimants.Seen(successor);
        Assert.Equal(queued.Id, (await f.Queue.TryClaimAsync(successor, CancellationToken.None))?.Id);
    }

    [Fact]
    public async Task Claim_TakesTheEarliestClaimDeadlineFirst_NotTheOldestJob()
    {
        using var h = new WallTestHarness();
        using var f = await RecognitionFixture.CreateAsync(h);
        var pod = await f.RunnerAsync("pod");
        var first = await f.EnqueueAsync(RecognitionLane.Interactive);
        var second = await f.EnqueueAsync(RecognitionLane.Interactive);

        // The job queued first waits longer for a runner (a later chunk of a split batch); the later one has the earlier deadline.
        await using (var db = h.CreateContext())
        {
            await db.RecognitionJobs.Where(j => j.Id == first.Id).ExecuteUpdateAsync(
                u => u.SetProperty(j => j.LeaseExpiresAt, second.LeaseExpiresAt + TimeSpan.FromSeconds(60)));
        }

        Assert.Equal(second.Id, (await f.Queue.TryClaimAsync(pod, CancellationToken.None))?.Id);
    }
}
