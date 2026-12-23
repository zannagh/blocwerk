// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Detection.Outlines;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Recognition;
using Blocwerk.Core.Recognition.Remote;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests;

/// <summary>
/// A big outline batch with several recognition worker processes: one job per process, run together, merged back in seed
/// order; with one process, today's single job; a failure or the caller's cancel ends all of them.
/// </summary>
public sealed class QueuedHoldOutlineBatchSplitTests
{
    private static readonly byte[] Photo = CaptureScenario.FlatJpeg(0, EnrichmentFakes.ImageSize, EnrichmentFakes.ImageSize);

    [Fact]
    public async Task TwoProcesses_TwoJobsAreBothClaimedBeforeEitherCompletes_AndMergeInSeedOrder()
    {
        using var s = await OutlineSplitSetup.CreateAsync(RecognitionMode.Queue, processes: 2);
        var seeds = Seeds(120);
        using var wall = RecognitionWallScope.Begin(s.Harness.WallId);

        var call = s.Batch.OutlineAsync(Photo, seeds, HoldOutlineBatchOptions.Jointly);
        await FakeRecognitionClaimant.QueuedAsync(s.Fixture, 2, call);
        var jobs = new[] { await s.Pods[0].ClaimAsync(), await s.Pods[1].ClaimAsync() };

        Assert.Equal(2, jobs.Select(j => j.Id).Distinct().Count());
        Assert.All(jobs, j => Assert.Equal(GpuJobStatus.Claimed, j.Status));
        Assert.Equal(120, jobs.Sum(j => FakeOutlineWorker.Read(s.Fixture, j).Request.GetProperty("seeds").GetArrayLength()));
        Assert.False(call.IsCompleted);
        await s.ServeAsync(jobs[0], s.Pods[0]);
        await s.ServeAsync(jobs[1], s.Pods[1]);

        var merged = await call;

        Assert.Equivalent(await Unsplit(seeds), merged, strict: true);
    }

    [Fact]
    public async Task OneProcess_IsOneJobWithAllSeeds()
    {
        using var s = await OutlineSplitSetup.CreateAsync(RecognitionMode.Queue, processes: 1);
        var seeds = Seeds(120);
        using var wall = RecognitionWallScope.Begin(s.Harness.WallId);

        var call = s.Batch.OutlineAsync(Photo, seeds, HoldOutlineBatchOptions.Jointly);
        var job = await s.Pods[0].ClaimAsync();
        Assert.Equal(120, FakeOutlineWorker.Read(s.Fixture, job).Request.GetProperty("seeds").GetArrayLength());
        await s.ServeAsync(job, s.Pods[0]);

        Assert.Equivalent(await Unsplit(seeds), await call, strict: true);
        Assert.Equal(1, s.Fixture.Harness.CreateContext().RecognitionJobs.Count());
    }

    [Fact]
    public async Task FewSeeds_StayOneJob_EvenWithManyProcesses()
    {
        using var s = await OutlineSplitSetup.CreateAsync(RecognitionMode.Queue, processes: 2);
        var seeds = Seeds(70);
        using var wall = RecognitionWallScope.Begin(s.Harness.WallId);

        var call = s.Batch.OutlineAsync(Photo, seeds, HoldOutlineBatchOptions.Jointly);
        var job = await s.Pods[0].ClaimAsync();
        Assert.Equal(70, FakeOutlineWorker.Read(s.Fixture, job).Request.GetProperty("seeds").GetArrayLength());
        await s.ServeAsync(job, s.Pods[0]);

        Assert.Equivalent(await Unsplit(seeds), await call, strict: true);
    }

    [Fact]
    public async Task Chunks_AreQueuedInOrder_AndWaitForARunnerInTurn_SoTheSecondIsNotCancelledWithOneClaimant()
    {
        using var s = await OutlineSplitSetup.CreateAsync(RecognitionMode.Queue, processes: 2);
        var seeds = Seeds(120);
        using var wall = RecognitionWallScope.Begin(s.Harness.WallId);

        // The clock ticks while the jobs are queued, so their creation order shows.
        using var ticking = new CancellationTokenSource();
        var ticks = Task.Run(async () =>
        {
            while (!ticking.IsCancellationRequested)
            {
                s.Fixture.Clock.Advance(TimeSpan.FromTicks(10));
                await Task.Yield();
            }
        });
        var call = s.Batch.OutlineAsync(Photo, seeds, HoldOutlineBatchOptions.Jointly);
        var queued = await FakeRecognitionClaimant.QueuedAsync(s.Fixture, 2, call);
        await ticking.CancelAsync();
        await ticks;

        // The job created first is chunk 0, the one with the shorter claim wait.
        var deadlines = queued.Select(j => j.LeaseExpiresAt!.Value).ToList();
        Assert.Equal(s.Fixture.Options.RunOf(RecognitionKinds.OutlineHolds, RecognitionLane.Interactive, 0, 60), deadlines[1] - deadlines[0] - (queued[1].CreatedAt - queued[0].CreatedAt));
        var first = await s.Pods[0].ClaimAsync();
        Assert.Equal(queued[0].Id, first.Id);
        await s.ServeAsync(first, s.Pods[0]);
        s.Fixture.Clock.Advance(s.Fixture.Options.InteractiveClaimWait + TimeSpan.FromSeconds(1));
        await Task.Delay(300);
        Assert.False(call.IsCompleted);
        var second = await s.Pods[0].ClaimAsync();
        await s.ServeAsync(second, s.Pods[0]);

        Assert.Equivalent(await Unsplit(seeds), await call, strict: true);
    }

    [Fact]
    public async Task Fallback_UnservedChunks_RunInTheAppOnce_OnlyForTheirSeeds()
    {
        using var s = await OutlineSplitSetup.CreateAsync(RecognitionMode.QueueWithFallback, processes: 2);
        var seeds = Seeds(120);
        using var wall = RecognitionWallScope.Begin(s.Harness.WallId);

        var call = s.Batch.OutlineAsync(Photo, seeds, HoldOutlineBatchOptions.Jointly);
        await FakeRecognitionClaimant.QueuedAsync(s.Fixture, 2, call);
        var served = await s.Pods[0].ClaimAsync();
        await s.ServeAsync(served, s.Pods[0]);
        s.Fixture.Clock.Advance(TimeSpan.FromMinutes(5));
        var merged = await call;

        var inApp = Assert.Single(s.InApp.Calls);
        Assert.Equal(60, inApp.Count);
        Assert.Equal(1, s.InApp.MaxConcurrent);
        Assert.Equivalent(await Unsplit(seeds), merged, strict: true);
    }

    [Fact]
    public async Task Fallback_OneChunkServed_TheSplitsOwnAppRunMarksOnlyTheUnservedJobDoneInTheApp()
    {
        using var s = await OutlineSplitSetup.CreateAsync(RecognitionMode.QueueWithFallback, processes: 2);
        using var wall = RecognitionWallScope.Begin(s.Harness.WallId);
        using var photo = RecognitionPhotoScope.Begin("abc");

        var call = s.Batch.OutlineAsync(Photo, Seeds(120), HoldOutlineBatchOptions.Jointly);
        await FakeRecognitionClaimant.QueuedAsync(s.Fixture, 2, call);
        var served = await s.Pods[0].ClaimAsync();
        await s.ServeAsync(served, s.Pods[0]);
        s.Fixture.Clock.Advance(TimeSpan.FromMinutes(5));
        await call;

        // The split's own in-app run (60 leftover seeds) did the marking: the batch did not return null to the outer fallback.
        Assert.Equal(60, Assert.Single(s.InApp.Calls).Count);
        await using var db = s.Harness.CreateContext();
        var unserved = await db.RecognitionJobs.SingleAsync(j => j.Id != served.Id);
        Assert.Equal((GpuJobStatus.Cancelled, RecognitionQueue.DoneInAppStage), (unserved.Status, unserved.Stage));
        var done = await s.Fixture.RowAsync(served.Id);
        Assert.Equal(GpuJobStatus.Succeeded, done.Status);
        Assert.NotEqual(RecognitionQueue.DoneInAppStage, done.Stage);
    }

    [Fact]
    public async Task Fallback_TheAppsRunOfTheLeftovers_MarksTheCancelledChunksDoneInTheApp()
    {
        using var s = await OutlineSplitSetup.CreateAsync(RecognitionMode.QueueWithFallback, processes: 2);
        using var wall = RecognitionWallScope.Begin(s.Harness.WallId);
        using var photo = RecognitionPhotoScope.Begin("abc");

        var call = s.Batch.OutlineAsync(Photo, Seeds(120), HoldOutlineBatchOptions.Jointly);
        var queued = await FakeRecognitionClaimant.QueuedAsync(s.Fixture, 2, call);
        s.Fixture.Clock.Advance(TimeSpan.FromMinutes(5));
        await call;

        foreach (var job in queued)
        {
            var row = await s.Fixture.RowAsync(job.Id);
            Assert.Equal((GpuJobStatus.Cancelled, RecognitionQueue.DoneInAppStage), (row.Status, row.Stage));
        }
    }

    [Fact]
    public async Task Fallback_NothingServed_RunsTheWholeBatchInTheAppOnce()
    {
        using var s = await OutlineSplitSetup.CreateAsync(RecognitionMode.QueueWithFallback, processes: 2);
        var seeds = Seeds(120);
        using var wall = RecognitionWallScope.Begin(s.Harness.WallId);

        var call = s.Batch.OutlineAsync(Photo, seeds, HoldOutlineBatchOptions.Jointly);
        await FakeRecognitionClaimant.QueuedAsync(s.Fixture, 2, call);
        s.Fixture.Clock.Advance(TimeSpan.FromMinutes(5));
        var merged = await call;

        Assert.Equal(120, Assert.Single(s.InApp.Calls).Count);
        Assert.Equal(1, s.InApp.MaxConcurrent);
        Assert.Equivalent(await Unsplit(seeds), merged, strict: true);
    }

    [Fact]
    public async Task StrictQueue_AFailedChunk_CancelsTheSibling_AndThrowsUnavailable()
    {
        using var s = await OutlineSplitSetup.CreateAsync(RecognitionMode.Queue, processes: 2);
        using var wall = RecognitionWallScope.Begin(s.Harness.WallId);

        var call = s.Batch.OutlineAsync(Photo, Seeds(120), HoldOutlineBatchOptions.Jointly);
        await FakeRecognitionClaimant.QueuedAsync(s.Fixture, 2, call);
        var failing = await s.Pods[0].ClaimAsync();
        var sibling = await s.Pods[1].ClaimAsync();
        await s.Pods[0].FailAsync(failing, "boom");

        await Assert.ThrowsAsync<ImageRecognitionUnavailableException>(() => call);
        Assert.Equal(GpuJobStatus.Cancelled, (await s.Fixture.RowAsync(sibling.Id)).Status);
        Assert.Empty(s.InApp.Calls);
    }

    [Fact]
    public async Task TheCallersCancel_CancelsEveryChunkJob()
    {
        using var s = await OutlineSplitSetup.CreateAsync(RecognitionMode.Queue, processes: 2);
        using var wall = RecognitionWallScope.Begin(s.Harness.WallId);
        using var cts = new CancellationTokenSource();

        var call = s.Batch.OutlineAsync(Photo, Seeds(120), HoldOutlineBatchOptions.Jointly, cts.Token);
        var queued = await FakeRecognitionClaimant.QueuedAsync(s.Fixture, 2, call);
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call);
        foreach (var job in queued)
        {
            Assert.Equal(GpuJobStatus.Cancelled, (await s.Fixture.RowAsync(job.Id)).Status);
        }
    }

    [Fact]
    public async Task Background_EachChunkHasItsOwnCallerKey()
    {
        using var s = await OutlineSplitSetup.CreateAsync(RecognitionMode.Queue, processes: 2);
        var seeds = Seeds(120);
        using var wall = RecognitionWallScope.Begin(s.Harness.WallId);

        var call = s.Batch.OutlineInBackgroundAsync(Photo, seeds, HoldOutlineBatchOptions.Separately, "shape-outlines:test", CancellationToken.None);
        await FakeRecognitionClaimant.QueuedAsync(s.Fixture, 2, call);
        var jobs = new[] { await s.Pods[0].ClaimAsync(), await s.Pods[1].ClaimAsync() };
        await s.ServeAsync(jobs[0], s.Pods[0]);
        await s.ServeAsync(jobs[1], s.Pods[1]);

        Assert.All(jobs, j => Assert.StartsWith("shape-outlines:test:", j.CallerKey));
        Assert.NotEqual(jobs[0].CallerKey, jobs[1].CallerKey);
        Assert.Equal(120, (await call).Outlines.Count);
    }

    [Fact]
    public async Task Background_ARestartWithAnotherProcessCount_TakesUpTheSameChunks()
    {
        using var s = await OutlineSplitSetup.CreateAsync(RecognitionMode.Queue, processes: 2);
        var seeds = Seeds(120);
        using var wall = RecognitionWallScope.Begin(s.Harness.WallId);
        var before = s.Batch.OutlineInBackgroundAsync(Photo, seeds, HoldOutlineBatchOptions.Separately, "shape-outlines:test", CancellationToken.None);
        var queued = await FakeRecognitionClaimant.QueuedAsync(s.Fixture, 2, before);

        // The app restarted and now sees three worker processes: a plan of three would orphan the two jobs.
        var after = s.BatchFor(3).OutlineInBackgroundAsync(Photo, seeds, HoldOutlineBatchOptions.Separately, "shape-outlines:test", CancellationToken.None);
        await Task.Delay(300);
        var jobs = new[] { await s.Pods[0].ClaimAsync(), await s.Pods[1].ClaimAsync() };
        await s.ServeAsync(jobs[0], s.Pods[0]);
        await s.ServeAsync(jobs[1], s.Pods[1]);

        Assert.Equal(queued.Select(j => j.Id).Order(), jobs.Select(j => j.Id).Order());
        Assert.Equal(120, (await after).Outlines.Count);
        await using var db = s.Harness.CreateContext();
        Assert.Equal(2, db.RecognitionJobs.Count());
        Assert.Equal(120, (await before).Outlines.Count);
    }

    [Fact]
    public async Task Background_AJobOfNoPlan_IsCancelledNotLeftBehind()
    {
        using var s = await OutlineSplitSetup.CreateAsync(RecognitionMode.Queue, processes: 2);
        using var wall = RecognitionWallScope.Begin(s.Harness.WallId);
        var orphan = await s.Fixture.EnqueueAsync(RecognitionLane.Background, RecognitionKinds.OutlineHolds, callerKey: "shape-outlines:test:0000000000000000");

        var call = s.Batch.OutlineInBackgroundAsync(Photo, Seeds(120), HoldOutlineBatchOptions.Separately, "shape-outlines:test", CancellationToken.None);
        await FakeRecognitionClaimant.QueuedAsync(s.Fixture, 2, call);
        var jobs = new[] { await s.Pods[0].ClaimAsync(), await s.Pods[1].ClaimAsync() };
        await s.ServeAsync(jobs[0], s.Pods[0]);
        await s.ServeAsync(jobs[1], s.Pods[1]);
        await call;

        Assert.Equal(GpuJobStatus.Cancelled, (await s.Fixture.RowAsync(orphan.Id)).Status);
        Assert.DoesNotContain(orphan.Id, jobs.Select(j => j.Id));
    }

    [Fact]
    public async Task Background_AFailedChunk_CancelsEveryChunkJob()
    {
        using var s = await OutlineSplitSetup.CreateAsync(RecognitionMode.Queue, processes: 2);
        using var wall = RecognitionWallScope.Begin(s.Harness.WallId);

        var call = s.Batch.OutlineInBackgroundAsync(Photo, Seeds(120), HoldOutlineBatchOptions.Separately, "shape-outlines:test", CancellationToken.None);
        await FakeRecognitionClaimant.QueuedAsync(s.Fixture, 2, call);
        var failing = await s.Pods[0].ClaimAsync();
        var sibling = await s.Pods[1].ClaimAsync();
        await s.Pods[0].FailAsync(failing, "boom");

        await Assert.ThrowsAsync<ImageRecognitionUnavailableException>(() => call);
        Assert.Equal(GpuJobStatus.Cancelled, (await s.Fixture.RowAsync(sibling.Id)).Status);
    }

    [Fact]
    public async Task Background_TheCallersCancel_LeavesTheChunkJobs_ForAResumedBatch()
    {
        using var s = await OutlineSplitSetup.CreateAsync(RecognitionMode.Queue, processes: 2);
        using var wall = RecognitionWallScope.Begin(s.Harness.WallId);
        using var cts = new CancellationTokenSource();
        var seeds = Seeds(120);

        var call = s.Batch.OutlineInBackgroundAsync(Photo, seeds, HoldOutlineBatchOptions.Separately, "shape-outlines:test", cts.Token);
        var queued = await FakeRecognitionClaimant.QueuedAsync(s.Fixture, 2, call);
        await cts.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call);

        foreach (var job in queued)
        {
            Assert.Equal(GpuJobStatus.Queued, (await s.Fixture.RowAsync(job.Id)).Status);
        }

        var resumed = s.BatchFor(3).OutlineInBackgroundAsync(Photo, seeds, HoldOutlineBatchOptions.Separately, "shape-outlines:test", CancellationToken.None);
        var jobs = new[] { await s.Pods[0].ClaimAsync(), await s.Pods[1].ClaimAsync() };
        await s.ServeAsync(jobs[0], s.Pods[0]);
        await s.ServeAsync(jobs[1], s.Pods[1]);

        Assert.Equal(queued.Select(j => j.Id).Order(), jobs.Select(j => j.Id).Order());
        Assert.Equal(120, (await resumed).Outlines.Count);
    }

    private static List<HoldSeed> Seeds(int count) =>
        [.. Enumerable.Range(0, count).Select(i => new HoldSeed(0.04 + (0.07 * (i % 12)), 0.04 + (0.07 * (i / 12)), 0.01, 0.02, 0.02))];

    private static Task<HoldOutlineBatchResult> Unsplit(IReadOnlyList<HoldSeed> seeds) =>
        new SessionHoldOutlineBatch(EnrichmentFakes.Outlines(), null).OutlineAsync(Photo, seeds, HoldOutlineBatchOptions.Jointly);
}
