// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Recognition;
using Blocwerk.Core.Runners;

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
    public async Task ARestartedProcess_GetsItsOwnSilentJobBack_AndNoOtherJobMeanwhile()
    {
        using var h = new WallTestHarness();
        using var f = await RecognitionFixture.CreateAsync(h);
        var row = await InstanceProcesses.RunnerAsync(f);
        var queued = await f.EnqueueAsync(RecognitionLane.Interactive);
        await f.EnqueueAsync(RecognitionLane.Interactive);
        await f.Queue.TryClaimAsync(InstanceProcesses.Process(row, "process-a"), CancellationToken.None);

        f.Clock.Advance(TimeSpan.FromSeconds(16));
        var (job, reattached) = await f.Queue.ClaimOrReattachAsync(InstanceProcesses.Process(row, "process-a2"), CancellationToken.None);

        Assert.True(reattached);
        Assert.Equal((queued.Id, "process-a2"), (job!.Id, job.ClaimToken));
    }
}
