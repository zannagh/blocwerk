// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Jobs;
using Blocwerk.Core.Recognition;

namespace Blocwerk.Core.Tests;

/// <summary>
/// The progress read model over a new wall's photo work: one item per batch of recognition jobs (finding holds, tracing
/// outlines) with the photos done, the remaining time only from something measured, and the scan's time from its history.
/// </summary>
public class JobProgressRecognitionTests
{
    private static readonly DateTimeOffset Now = JobProgressReaderTests.Now;

    [Fact]
    public async Task FivePhotos_AreOneItem_TwoDone_OneHalfThrough_TwoWaiting()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var start = Now.AddSeconds(-30);
        await AddAsync(h, h.WallId, RecognitionKinds.DetectHolds, GpuJobStatus.Succeeded, start, completed: Now.AddSeconds(-20));
        await AddAsync(h, h.WallId, RecognitionKinds.DetectHolds, GpuJobStatus.Succeeded, start, completed: Now.AddSeconds(-10));
        await AddAsync(h, h.WallId, RecognitionKinds.DetectHolds, GpuJobStatus.Running, start, progress: 0.5);
        await AddAsync(h, h.WallId, RecognitionKinds.DetectHolds, GpuJobStatus.Queued, start);
        await AddAsync(h, h.WallId, RecognitionKinds.DetectHolds, GpuJobStatus.Queued, start);

        var job = Assert.Single((await JobProgressReaderTests.ReadAsync(h)).Jobs);

        Assert.Equal((JobKinds.HoldDetection, JobStates.Running, 2, 5), (job.Kind, job.State, job.Step, job.TotalSteps));
        Assert.Equal(50.0, job.Percent);
        Assert.Equal("Finding holds: 2 of 5 photos", job.Detail);
        Assert.StartsWith($"holdDetection:{h.WallId}:", job.Id);

        // 2.5 of 5 photos in 30 s: another 30 s.
        Assert.Equal((30.0, JobEtaSources.Rate), (job.EtaSeconds, job.EtaSource));
    }

    [Fact]
    public async Task BeforeTheMinimumWindow_AndWithoutHistory_ThereIsNoRemainingTime()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var start = Now.AddSeconds(-5);
        await AddAsync(h, h.WallId, RecognitionKinds.OutlineHolds, GpuJobStatus.Succeeded, start, completed: Now.AddSeconds(-2));
        await AddAsync(h, h.WallId, RecognitionKinds.OutlineHolds, GpuJobStatus.Running, start, progress: 0.5);

        var job = Assert.Single((await JobProgressReaderTests.ReadAsync(h)).Jobs);

        Assert.Equal((JobKinds.HoldOutline, 75.0), (job.Kind, job.Percent));
        Assert.Equal((null, null), (job.EtaSeconds, job.EtaSource));
    }

    [Fact]
    public async Task WithoutARate_TheUsualTimeOfAPhotoTimesThePhotosLeftIsTheEstimate()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        foreach (var seconds in new[] { 20, 30, 40 })
        {
            var created = Now.AddDays(-3);
            await AddAsync(h, h.WallId, RecognitionKinds.DetectHolds, GpuJobStatus.Succeeded, created, completed: created.AddSeconds(seconds));
        }

        var start = Now.AddSeconds(-5);
        await AddAsync(h, h.WallId, RecognitionKinds.DetectHolds, GpuJobStatus.Running, start);
        await AddAsync(h, h.WallId, RecognitionKinds.DetectHolds, GpuJobStatus.Queued, start);
        await AddAsync(h, h.WallId, RecognitionKinds.DetectHolds, GpuJobStatus.Queued, start);

        var job = Assert.Single((await JobProgressReaderTests.ReadAsync(h)).Jobs);

        Assert.Equal((0, 3), (job.Step, job.TotalSteps));
        Assert.Equal((90.0, JobEtaSources.History), (job.EtaSeconds, job.EtaSource));
    }

    [Fact]
    public async Task AnEndedBatch_IsTheNewestGroup_AFailedPhotoFailsIt_AndAnotherWallIsNotListed()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var other = await AddWallAsync(h);
        var old = Now.AddHours(-5);
        await AddAsync(h, h.WallId, RecognitionKinds.OutlineHolds, GpuJobStatus.Succeeded, old, completed: old.AddMinutes(1));
        var recent = Now.AddMinutes(-30);
        await AddAsync(h, h.WallId, RecognitionKinds.OutlineHolds, GpuJobStatus.Succeeded, recent, completed: recent.AddMinutes(1));
        await AddAsync(h, h.WallId, RecognitionKinds.OutlineHolds, GpuJobStatus.Failed, recent.AddMinutes(1), completed: recent.AddMinutes(2), error: "no seeds");
        await AddAsync(h, other, RecognitionKinds.DetectHolds, GpuJobStatus.Running, Now.AddSeconds(-30));

        var mine = await new JobProgressReader(h.RootContextFactory, clock: new MutableTestClock(Now))
            .ReadAsync(new JobProgressScope(new HashSet<Guid> { h.WallId }, TimeSpan.FromHours(24)), default);

        var job = Assert.Single(mine.Jobs);
        Assert.Equal((JobStates.Failed, 2, 2, "no seeds"), (job.State, job.Step, job.TotalSteps, job.LastError));
        Assert.Equal(h.WallId, job.WallId);
        Assert.Equal(other, Assert.Single((await JobProgressReaderTests.ReadAsync(h)).Jobs, j => j.State == JobStates.Running).WallId);
    }

    [Fact]
    public async Task AScanBeingProcessed_HasARemainingTimeFromTheScansProcessedBefore()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        foreach (var _ in Enumerable.Range(0, 3))
        {
            await AddScanAsync(h, GpuJobStatus.Succeeded, Now.AddDays(-2), Now.AddDays(-2).AddSeconds(100));
        }

        await AddScanAsync(h, GpuJobStatus.Running, Now.AddSeconds(-40), null);

        var job = Assert.Single((await JobProgressReaderTests.ReadAsync(h)).Jobs, j => j.State == JobStates.Running);

        Assert.Equal((JobKinds.GpuScan, "processing"), (job.Kind, job.Stage));
        Assert.Equal((60.0, JobEtaSources.History), (job.EtaSeconds, job.EtaSource));
    }

    private static async Task AddAsync(
        WallTestHarness h, Guid wallId, string kind, GpuJobStatus status, DateTimeOffset created, double progress = 0, DateTimeOffset? completed = null, string? error = null)
    {
        await using var db = h.CreateContext();
        db.RecognitionJobs.Add(new RecognitionJob
        {
            Kind = kind, WallId = wallId, Status = status, InputSha256 = "x", CreatedAt = created, Progress = progress, CompletedAt = completed, Error = error,
        });
        await db.SaveChangesAsync();
    }

    private static async Task AddScanAsync(WallTestHarness h, GpuJobStatus status, DateTimeOffset claimed, DateTimeOffset? completed)
    {
        var capture = await CaptureTimelineTests.AddAsync(h, WallCaptureStatus.Succeeded);
        await using var db = h.CreateContext();
        db.GpuJobs.Add(new GpuJob
        {
            WallId = h.WallId, CaptureId = capture, GeometryModelId = Guid.NewGuid(), Kind = GpuJobKind.ProcessScan, Status = status, ClaimedAt = claimed, CompletedAt = completed, CreatedAt = claimed,
            BundlePath = "b", BundleSha256 = "s", PreparedPath = "p",
        });
        await db.SaveChangesAsync();
    }

    private static async Task<Guid> AddWallAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        var wall = new Wall { Name = "Other wall", OwnerId = h.Owner.Id };
        db.Walls.Add(wall);
        await db.SaveChangesAsync();
        return wall.Id;
    }
}
