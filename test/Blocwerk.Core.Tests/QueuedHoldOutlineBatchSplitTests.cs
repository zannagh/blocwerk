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
        using var s = await Setup.CreateAsync(RecognitionMode.Queue, processes: 2);
        var seeds = Seeds(120);
        using var wall = RecognitionWallScope.Begin(s.Harness.WallId);

        var call = s.Batch.OutlineAsync(Photo, seeds, HoldOutlineBatchOptions.Jointly);
        await FakeRecognitionClaimant.QueuedAsync(s.Fixture, 2);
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
        using var s = await Setup.CreateAsync(RecognitionMode.Queue, processes: 1);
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
        using var s = await Setup.CreateAsync(RecognitionMode.Queue, processes: 2);
        var seeds = Seeds(70);
        using var wall = RecognitionWallScope.Begin(s.Harness.WallId);

        var call = s.Batch.OutlineAsync(Photo, seeds, HoldOutlineBatchOptions.Jointly);
        var job = await s.Pods[0].ClaimAsync();
        Assert.Equal(70, FakeOutlineWorker.Read(s.Fixture, job).Request.GetProperty("seeds").GetArrayLength());
        await s.ServeAsync(job, s.Pods[0]);

        Assert.Equivalent(await Unsplit(seeds), await call, strict: true);
    }

    [Fact]
    public async Task Chunks_WaitForARunnerInTurn_SoTheSecondIsNotCancelledWithOneClaimant()
    {
        using var s = await Setup.CreateAsync(RecognitionMode.Queue, processes: 2);
        var seeds = Seeds(120);
        using var wall = RecognitionWallScope.Begin(s.Harness.WallId);

        var call = s.Batch.OutlineAsync(Photo, seeds, HoldOutlineBatchOptions.Jointly);
        var queued = await FakeRecognitionClaimant.QueuedAsync(s.Fixture, 2);
        var deadlines = queued.Select(j => j.LeaseExpiresAt!.Value).Order().ToList();

        Assert.Equal(s.Fixture.Options.RunOf(RecognitionKinds.OutlineHolds, RecognitionLane.Interactive, 0, 60), deadlines[1] - deadlines[0]);

        // Both were queued in the same instant; the runner takes the earlier deadline first, as it does when they are queued in turn.
        var earlier = queued.First(j => j.LeaseExpiresAt == deadlines[0]);
        await using (var db = s.Harness.CreateContext())
        {
            await db.RecognitionJobs.Where(j => j.Id == earlier.Id)
                .ExecuteUpdateAsync(u => u.SetProperty(j => j.CreatedAt, earlier.CreatedAt - TimeSpan.FromSeconds(1)));
        }

        var first = await s.Pods[0].ClaimAsync();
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
        using var s = await Setup.CreateAsync(RecognitionMode.QueueWithFallback, processes: 2);
        var seeds = Seeds(120);
        using var wall = RecognitionWallScope.Begin(s.Harness.WallId);

        var call = s.Batch.OutlineAsync(Photo, seeds, HoldOutlineBatchOptions.Jointly);
        await FakeRecognitionClaimant.QueuedAsync(s.Fixture, 2);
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
    public async Task Fallback_NothingServed_RunsTheWholeBatchInTheAppOnce()
    {
        using var s = await Setup.CreateAsync(RecognitionMode.QueueWithFallback, processes: 2);
        var seeds = Seeds(120);
        using var wall = RecognitionWallScope.Begin(s.Harness.WallId);

        var call = s.Batch.OutlineAsync(Photo, seeds, HoldOutlineBatchOptions.Jointly);
        await FakeRecognitionClaimant.QueuedAsync(s.Fixture, 2);
        s.Fixture.Clock.Advance(TimeSpan.FromMinutes(5));
        var merged = await call;

        Assert.Equal(120, Assert.Single(s.InApp.Calls).Count);
        Assert.Equal(1, s.InApp.MaxConcurrent);
        Assert.Equivalent(await Unsplit(seeds), merged, strict: true);
    }

    [Fact]
    public async Task StrictQueue_AFailedChunk_CancelsTheSibling_AndThrowsUnavailable()
    {
        using var s = await Setup.CreateAsync(RecognitionMode.Queue, processes: 2);
        using var wall = RecognitionWallScope.Begin(s.Harness.WallId);

        var call = s.Batch.OutlineAsync(Photo, Seeds(120), HoldOutlineBatchOptions.Jointly);
        await FakeRecognitionClaimant.QueuedAsync(s.Fixture, 2);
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
        using var s = await Setup.CreateAsync(RecognitionMode.Queue, processes: 2);
        using var wall = RecognitionWallScope.Begin(s.Harness.WallId);
        using var cts = new CancellationTokenSource();

        var call = s.Batch.OutlineAsync(Photo, Seeds(120), HoldOutlineBatchOptions.Jointly, cts.Token);
        var queued = await FakeRecognitionClaimant.QueuedAsync(s.Fixture, 2);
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
        using var s = await Setup.CreateAsync(RecognitionMode.Queue, processes: 2);
        var seeds = Seeds(120);
        using var wall = RecognitionWallScope.Begin(s.Harness.WallId);

        var call = s.Batch.OutlineInBackgroundAsync(Photo, seeds, HoldOutlineBatchOptions.Separately, "shape-outlines:test", CancellationToken.None);
        await FakeRecognitionClaimant.QueuedAsync(s.Fixture, 2);
        var jobs = new[] { await s.Pods[0].ClaimAsync(), await s.Pods[1].ClaimAsync() };
        await s.ServeAsync(jobs[0], s.Pods[0]);
        await s.ServeAsync(jobs[1], s.Pods[1]);

        Assert.All(jobs, j => Assert.StartsWith("shape-outlines:test:", j.CallerKey));
        Assert.NotEqual(jobs[0].CallerKey, jobs[1].CallerKey);
        Assert.Equal(120, (await call).Outlines.Count);
    }

    private static List<HoldSeed> Seeds(int count) =>
        [.. Enumerable.Range(0, count).Select(i => new HoldSeed(0.04 + (0.07 * (i % 12)), 0.04 + (0.07 * (i / 12)), 0.01, 0.02, 0.02))];

    private static Task<HoldOutlineBatchResult> Unsplit(IReadOnlyList<HoldSeed> seeds) =>
        new SessionHoldOutlineBatch(EnrichmentFakes.Outlines(), null).OutlineAsync(Photo, seeds, HoldOutlineBatchOptions.Jointly);

    /// <summary>A recognition fixture, an instance runner with <c>processes</c> worker processes that were seen claiming, and the queued batch over them.</summary>
    private sealed class Setup : IDisposable
    {
        public required WallTestHarness Harness { get; init; }

        public required RecognitionFixture Fixture { get; init; }

        public required FakeRecognitionClaimant[] Pods { get; init; }

        public required QueuedHoldOutlineBatch Batch { get; init; }

        public required RecordingOutlineBatch InApp { get; init; }

        public static async Task<Setup> CreateAsync(RecognitionMode mode, int processes)
        {
            var harness = new WallTestHarness();
            var fixture = await FakeRecognitionClaimant.FixtureAsync(harness, mode);
            var row = await InstanceProcesses.RunnerAsync(fixture);
            var claimants = new RecognitionClaimants(fixture.Clock);
            var pods = Enumerable.Range(0, processes).Select(i => InstanceProcesses.Process(row, $"process-{i}")).ToArray();
            foreach (var pod in pods)
            {
                claimants.Seen(pod);
            }

            var inApp = new RecordingOutlineBatch(new SessionHoldOutlineBatch(EnrichmentFakes.Outlines(), null));
            return new Setup
            {
                Harness = harness,
                Fixture = fixture,
                Pods = [.. pods.Select(p => new FakeRecognitionClaimant(fixture, p))],
                InApp = inApp,
                Batch = new QueuedHoldOutlineBatch(inApp, FakeRecognitionClaimant.Caller(fixture), NullLogger<QueuedHoldOutlineBatch>.Instance, claimants),
            };
        }

        /// <summary>Completes <paramref name="job"/> the way the recognition worker answers it.</summary>
        public async Task ServeAsync(RecognitionJob job, FakeRecognitionClaimant pod)
        {
            var (request, photo) = FakeOutlineWorker.Read(Fixture, job);
            var seeds = request.GetProperty("seeds").EnumerateArray()
                .Select(e => new HoldSeed(
                    e.GetProperty("x").GetDouble(), e.GetProperty("y").GetDouble(), e.GetProperty("radius").GetDouble(),
                    e.GetProperty("boxWidth").GetDouble(), e.GetProperty("boxHeight").GetDouble()))
                .ToList();
            var outlined = await new SessionHoldOutlineBatch(EnrichmentFakes.Outlines(), null).OutlineAsync(photo, seeds, HoldOutlineBatchOptions.Jointly);
            await pod.CompleteAsync(job, FakeOutlineWorker.Result(outlined.Outlines));
        }

        public void Dispose()
        {
            Fixture.Dispose();
            Harness.Dispose();
        }
    }
}
