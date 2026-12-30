// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Jobs;
using Blocwerk.Core.Recognition;
using Blocwerk.Core.Recognition.Remote;

namespace Blocwerk.Core.Tests;

/// <summary>
/// The progress read model over a new wall's photo work: one item per batch of photo jobs (finding holds, tracing outlines)
/// with the photos done, the remaining time only from something measured, and the scan's time from its history.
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
        await AddAsync(h, h.WallId, "a", GpuJobStatus.Succeeded, start, completed: Now.AddSeconds(-20));
        await AddAsync(h, h.WallId, "b", GpuJobStatus.Succeeded, start, completed: Now.AddSeconds(-10));
        await AddAsync(h, h.WallId, "c", GpuJobStatus.Running, start, progress: 0.5);
        await AddAsync(h, h.WallId, "d", GpuJobStatus.Queued, start);
        await AddAsync(h, h.WallId, "e", GpuJobStatus.Queued, start);

        var job = Assert.Single((await JobProgressReaderTests.ReadAsync(h)).Jobs);

        Assert.Equal((JobKinds.HoldDetection, JobStates.Running, 2, 5), (job.Kind, job.State, job.Step, job.TotalSteps));
        Assert.Equal(50.0, job.Percent);
        Assert.Equal("Finding holds: 2 of 5 photos", job.Detail);
        Assert.StartsWith($"holdDetection:{h.WallId}:", job.Id);

        // 2.5 of 5 photos in 30 s: another 30 s.
        Assert.Equal((30.0, JobEtaSources.Rate), (job.EtaSeconds, job.EtaSource));
    }

    [Fact]
    public async Task OnlyPhotoJobsAreListed_AHoldSearch_AFollowUp_ARetrace_OrAKeylessJob_IsNot()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        foreach (var key in new[] { "capture-holds@2:abc", "shape-outlines:xyz", "hold-search:1", null })
        {
            await AddAsync(h, h.WallId, key, GpuJobStatus.Running, Now.AddSeconds(-30), raw: true);
        }

        Assert.Empty((await JobProgressReaderTests.ReadAsync(h)).Jobs);

        await AddAsync(h, h.WallId, "mine", GpuJobStatus.Running, Now.AddSeconds(-30));
        Assert.Equal(1, Assert.Single((await JobProgressReaderTests.ReadAsync(h)).Jobs).TotalSteps);
    }

    [Fact]
    public async Task TwoOutlineJobsOfOnePhoto_AreOnePhoto_DoneWhenBothHaveEnded()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        await AddAsync(h, h.WallId, "p", GpuJobStatus.Succeeded, Now.AddSeconds(-30), completed: Now.AddSeconds(-20), kind: RecognitionKinds.OutlineHolds);
        await AddAsync(h, h.WallId, "p", GpuJobStatus.Running, Now.AddSeconds(-30), progress: 0.5, kind: RecognitionKinds.OutlineHolds);

        var job = Assert.Single((await JobProgressReaderTests.ReadAsync(h)).Jobs);
        Assert.Equal((JobKinds.HoldOutline, 0, 1, 75.0), (job.Kind, job.Step, job.TotalSteps, job.Percent));

        await using var db = h.CreateContext();
        foreach (var running in db.RecognitionJobs.Where(j => j.Status == GpuJobStatus.Running).ToList())
        {
            running.Status = GpuJobStatus.Succeeded;
            running.CompletedAt = Now.AddSeconds(-5);
        }

        await db.SaveChangesAsync();
        job = Assert.Single((await JobProgressReaderTests.ReadAsync(h)).Jobs);
        Assert.Equal((JobStates.Succeeded, 1, 1), (job.State, job.Step, job.TotalSteps));
    }

    [Fact]
    public async Task BeforeTheMinimumWindow_AndWithoutHistory_ThereIsNoRemainingTime()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var start = Now.AddSeconds(-5);
        await AddAsync(h, h.WallId, "a", GpuJobStatus.Succeeded, start, completed: Now.AddSeconds(-2), kind: RecognitionKinds.OutlineHolds);
        await AddAsync(h, h.WallId, "b", GpuJobStatus.Running, start, progress: 0.5, kind: RecognitionKinds.OutlineHolds);

        var job = Assert.Single((await JobProgressReaderTests.ReadAsync(h)).Jobs);

        Assert.Equal((JobKinds.HoldOutline, 75.0), (job.Kind, job.Percent));
        Assert.Equal((null, null), (job.EtaSeconds, job.EtaSource));
    }

    [Fact]
    public async Task TheUsualServiceTime_NotTheWaitInTheQueue_TimesThePhotosLeftLessWhatRunsAlready()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        await AddHistoryAsync(h, queueWait: TimeSpan.FromHours(1), 20, 30, 40);
        var start = Now.AddSeconds(-5);
        await AddAsync(h, h.WallId, "a", GpuJobStatus.Running, start, claimed: start);
        await AddAsync(h, h.WallId, "b", GpuJobStatus.Queued, start);
        await AddAsync(h, h.WallId, "c", GpuJobStatus.Queued, start);

        var job = Assert.Single((await JobProgressReaderTests.ReadAsync(h)).Jobs);

        // Median 30 s, three photos left, one running for 5 s.
        Assert.Equal((0, 3), (job.Step, job.TotalSteps));
        Assert.Equal((85.0, JobEtaSources.History), (job.EtaSeconds, job.EtaSource));
    }

    [Fact]
    public async Task WhileNothingIsClaimed_OrAfterAnOverrun_ThereIsNoRemainingTime()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        await AddHistoryAsync(h, queueWait: TimeSpan.Zero, 20, 30, 40);
        await AddAsync(h, h.WallId, "a", GpuJobStatus.Queued, Now.AddSeconds(-5));
        await AddAsync(h, h.WallId, "b", GpuJobStatus.Queued, Now.AddSeconds(-5));

        var waiting = Assert.Single((await JobProgressReaderTests.ReadAsync(h)).Jobs);
        Assert.Equal((JobStates.Queued, null), (waiting.State, waiting.EtaSeconds));

        // Two photos at 30 s each: past 60 s in, the usual time says nothing any more.
        await using var db = h.CreateContext();
        foreach (var job in db.RecognitionJobs.Where(j => j.Status == GpuJobStatus.Queued).ToList())
        {
            job.CreatedAt = Now.AddSeconds(-200);
            job.Status = job.CallerKey == "photo:a" ? GpuJobStatus.Running : GpuJobStatus.Queued;
            job.RunDeadlineAt = Now.AddSeconds(-150 + job.RunSeconds);
        }

        await db.SaveChangesAsync();
        var overran = Assert.Single((await JobProgressReaderTests.ReadAsync(h)).Jobs);
        Assert.Equal((JobStates.Running, null, null), (overran.State, overran.EtaSeconds, overran.EtaSource));
    }

    [Fact]
    public async Task FivePhotosAMinuteApart_AreOneBatch_WithTheSameIdWhenTheLastOneEnds()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        foreach (var i in Enumerable.Range(0, 5))
        {
            var created = Now.AddSeconds(-240 + (60 * i));
            await AddAsync(h, h.WallId, $"p{i}", i < 4 ? GpuJobStatus.Succeeded : GpuJobStatus.Running, created, completed: i < 4 ? created.AddSeconds(20) : null);
        }

        var running = Assert.Single((await JobProgressReaderTests.ReadAsync(h)).Jobs);
        Assert.Equal((JobStates.Running, 4, 5), (running.State, running.Step, running.TotalSteps));

        await using var db = h.CreateContext();
        var last = db.RecognitionJobs.Single(j => j.Status == GpuJobStatus.Running);
        last.Status = GpuJobStatus.Succeeded;
        last.CompletedAt = Now;
        await db.SaveChangesAsync();

        var done = Assert.Single((await JobProgressReaderTests.ReadAsync(h)).Jobs);
        Assert.Equal((JobStates.Succeeded, 5, 5, running.Id), (done.State, done.Step, done.TotalSteps, done.Id));
    }

    [Fact]
    public async Task AnEndedBatch_IsTheNewestGroup_AFailedPhotoFailsIt_AndAnotherWallIsNotListed()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var other = await AddWallAsync(h);
        var old = Now.AddHours(-5);
        await AddAsync(h, h.WallId, "old", GpuJobStatus.Succeeded, old, completed: old.AddMinutes(1), kind: RecognitionKinds.OutlineHolds);
        var recent = Now.AddMinutes(-30);
        await AddAsync(h, h.WallId, "a", GpuJobStatus.Succeeded, recent, completed: recent.AddMinutes(1), kind: RecognitionKinds.OutlineHolds);
        await AddAsync(h, h.WallId, "b", GpuJobStatus.Failed, recent.AddMinutes(1), completed: recent.AddMinutes(2), error: "no seeds", kind: RecognitionKinds.OutlineHolds);
        await AddAsync(h, other, "c", GpuJobStatus.Running, Now.AddSeconds(-30));

        var mine = await new JobProgressReader(h.RootContextFactory, clock: new MutableTestClock(Now))
            .ReadAsync(new JobProgressScope(new HashSet<Guid> { h.WallId }, TimeSpan.FromHours(24)), default);

        var job = Assert.Single(mine.Jobs);
        Assert.Equal((JobStates.Failed, 2, 2, "no seeds"), (job.State, job.Step, job.TotalSteps, job.LastError));
        Assert.Equal(h.WallId, job.WallId);
        Assert.Equal(other, Assert.Single((await JobProgressReaderTests.ReadAsync(h)).Jobs, j => j.State == JobStates.Running).WallId);
    }

    [Fact]
    public async Task ACancelledPhoto_CancelsTheBatch_UnlessAnotherJobSucceededAfterIt()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var created = Now.AddMinutes(-5);
        await AddAsync(h, h.WallId, "a", GpuJobStatus.Cancelled, created, completed: created.AddSeconds(30), error: "no runner took it");

        var cancelled = Assert.Single((await JobProgressReaderTests.ReadAsync(h)).Jobs);
        Assert.Equal((JobStates.Cancelled, "no runner took it"), (cancelled.State, cancelled.LastError));

        await AddAsync(h, h.WallId, "a", GpuJobStatus.Succeeded, created.AddSeconds(40), completed: created.AddSeconds(60));
        Assert.Equal(JobStates.Succeeded, Assert.Single((await JobProgressReaderTests.ReadAsync(h)).Jobs).State);
    }

    [Fact]
    public async Task AJobQueuedInAPhotoScope_IsKeyedToThePhoto_UnlessItHasAKeyOfItsOwn()
    {
        using var h = new WallTestHarness();
        using var f = await RecognitionFixture.CreateAsync(h);
        var keyless = await f.EnqueueAsync(RecognitionLane.Interactive);
        RecognitionJob inScope;
        RecognitionJob own;
        using (RecognitionPhotoScope.Begin("abc"))
        {
            inScope = await f.EnqueueAsync(RecognitionLane.Interactive);
            own = await f.EnqueueAsync(RecognitionLane.Interactive, callerKey: "capture-holds@2:x");
        }

        Assert.Equal((null, "photo:abc", "capture-holds@2:x"), (keyless.CallerKey, inScope.CallerKey, own.CallerKey));
        Assert.Null(RecognitionPhotoScope.CallerKey);
    }

    [Fact]
    public async Task TheWaitInTheQueue_DoesNotUseUpTheUsualTime()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        await AddHistoryAsync(h, queueWait: TimeSpan.Zero, 20, 30, 40);
        var queued = Now.AddSeconds(-125);
        await AddAsync(h, h.WallId, "a", GpuJobStatus.Running, queued, claimed: Now.AddSeconds(-5));
        await AddAsync(h, h.WallId, "b", GpuJobStatus.Queued, queued);
        await AddAsync(h, h.WallId, "c", GpuJobStatus.Queued, queued);

        var job = Assert.Single((await JobProgressReaderTests.ReadAsync(h)).Jobs);

        Assert.Equal((85.0, JobEtaSources.History), (job.EtaSeconds, job.EtaSource));
    }

    [Fact]
    public async Task APhotoOutlinedInParts_TakesOffThePartsThatAreDone()
    {
        const string outline = RecognitionKinds.OutlineHolds;
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        foreach (var day in new[] { 2, 3, 4 })
        {
            // Two parts of 30 s each: the photo took a minute.
            var old = Now.AddDays(-day);
            await AddAsync(h, h.WallId, "old", GpuJobStatus.Succeeded, old, completed: old.AddSeconds(30), kind: outline);
            await AddAsync(h, h.WallId, "old", GpuJobStatus.Succeeded, old, claimed: old.AddSeconds(30), completed: old.AddSeconds(60), kind: outline);
        }

        var start = Now.AddSeconds(-15);
        await AddAsync(h, h.WallId, "a", GpuJobStatus.Succeeded, start, completed: start.AddSeconds(10), kind: outline);
        await AddAsync(h, h.WallId, "a", GpuJobStatus.Running, start, claimed: start.AddSeconds(10), kind: outline);
        await AddAsync(h, h.WallId, "a", GpuJobStatus.Queued, start, kind: outline);
        await AddAsync(h, h.WallId, "a", GpuJobStatus.Queued, start, kind: outline);

        var job = Assert.Single((await JobProgressReaderTests.ReadAsync(h)).Jobs, j => j.State == JobStates.Running);

        Assert.Equal((45.0, JobEtaSources.History), (job.EtaSeconds, job.EtaSource));
    }

    [Fact]
    public async Task TheHistory_IsReadOnceAMinute()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        await AddHistoryAsync(h, queueWait: TimeSpan.Zero, 20, 30, 40);
        var start = Now.AddSeconds(-5);
        await AddAsync(h, h.WallId, "a", GpuJobStatus.Running, start, claimed: start);
        await AddAsync(h, h.WallId, "b", GpuJobStatus.Queued, start);
        await AddAsync(h, h.WallId, "c", GpuJobStatus.Queued, start);
        var clock = new MutableTestClock(Now);
        var reader = new JobProgressReader(h.RootContextFactory, clock: clock);
        var scope = new JobProgressScope(null, TimeSpan.FromHours(24));

        Assert.Equal(85.0, Assert.Single((await reader.ReadAsync(scope, default)).Jobs).EtaSeconds);

        await AddHistoryAsync(h, queueWait: TimeSpan.Zero, 100, 100, 100);
        Assert.Equal(85.0, Assert.Single((await reader.ReadAsync(scope, default)).Jobs).EtaSeconds);

        // A minute on the history is read again: median 70 s, three photos left, the running one capped at 66 s.
        clock.Advance(TimeSpan.FromSeconds(61));
        Assert.Equal(144.0, Assert.Single((await reader.ReadAsync(scope, default)).Jobs).EtaSeconds);
    }

    [Fact]
    public async Task AGapOfOverTenMinutes_StartsANewBatch_UnlessWorkIsStillRunning_AndStaleWorkIsIgnored()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        const string outline = RecognitionKinds.OutlineHolds;
        await AddAsync(h, h.WallId, "a", GpuJobStatus.Succeeded, Now.AddMinutes(-60), completed: Now.AddMinutes(-59), kind: outline);
        await AddAsync(h, h.WallId, "b", GpuJobStatus.Queued, Now.AddMinutes(-30), kind: outline);
        await AddAsync(h, h.WallId, "c", GpuJobStatus.Running, Now.AddMinutes(-90));
        await AddAsync(h, h.WallId, "d", GpuJobStatus.Running, Now.AddMinutes(-60));
        await AddAsync(h, h.WallId, "stale", GpuJobStatus.Running, Now.AddHours(-3), kind: RecognitionKinds.DetectHolds);

        var jobs = (await JobProgressReaderTests.ReadAsync(h)).Jobs;

        Assert.Equal(1, Assert.Single(jobs, j => j.Kind == JobKinds.HoldOutline).TotalSteps);
        Assert.Equal(2, Assert.Single(jobs, j => j.Kind == JobKinds.HoldDetection).TotalSteps);
    }

    [Fact]
    public async Task ALongSequentialBatch_KeepsItsCountAndId_UnderAShortWindow()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        foreach (var i in Enumerable.Range(0, 34))
        {
            var created = Now.AddMinutes(-99 + (3 * i));
            await AddAsync(h, h.WallId, $"p{i}", i < 33 ? GpuJobStatus.Succeeded : GpuJobStatus.Running, created, completed: i < 33 ? created.AddMinutes(1) : null);
        }

        var shortWindow = Assert.Single((await JobProgressReaderTests.ReadAsync(h, TimeSpan.FromHours(1))).Jobs);
        var runningOnly = Assert.Single((await JobProgressReaderTests.ReadAsync(h, TimeSpan.Zero)).Jobs);
        var day = Assert.Single((await JobProgressReaderTests.ReadAsync(h)).Jobs);

        Assert.Equal((33, 34), (shortWindow.Step, shortWindow.TotalSteps));
        Assert.Equal((shortWindow.Id, shortWindow.Id), (runningOnly.Id, day.Id));
        Assert.Equal((33, 34), (runningOnly.Step, runningOnly.TotalSteps));
    }

    [Fact]
    public async Task APhotoTheAppDidItself_AfterNoRunnerTookIt_IsDone_ButAnUnmarkedCancelIsNot()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var created = Now.AddMinutes(-5);
        await AddAsync(h, h.WallId, "a", GpuJobStatus.Cancelled, created, completed: created.AddSeconds(20), error: "no runner took it", stage: RecognitionQueue.DoneInAppStage);
        await AddAsync(h, h.WallId, "b", GpuJobStatus.Succeeded, created, completed: created.AddSeconds(30));

        var done = Assert.Single((await JobProgressReaderTests.ReadAsync(h)).Jobs);
        Assert.Equal((JobStates.Succeeded, 2, 2, null), (done.State, done.Step, done.TotalSteps, done.LastError));

        await AddAsync(h, h.WallId, "c", GpuJobStatus.Cancelled, created, completed: created.AddSeconds(20), error: "no runner took it");
        var cancelled = Assert.Single((await JobProgressReaderTests.ReadAsync(h)).Jobs);
        Assert.Equal((JobStates.Cancelled, "no runner took it"), (cancelled.State, cancelled.LastError));
    }

    [Fact]
    public async Task TheRate_RunsFromTheFirstClaim_NotFromTheQueue()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var queued = Now.AddSeconds(-500);
        await AddAsync(h, h.WallId, "a", GpuJobStatus.Succeeded, queued, completed: Now.AddSeconds(-10), claimed: Now.AddSeconds(-30));
        await AddAsync(h, h.WallId, "b", GpuJobStatus.Running, queued, progress: 0.5, claimed: Now.AddSeconds(-10));

        var job = Assert.Single((await JobProgressReaderTests.ReadAsync(h)).Jobs);

        // 1.5 of 2 photos in the 30 s since the first claim: 10 s left.
        Assert.Equal((10.0, JobEtaSources.Rate), (job.EtaSeconds, job.EtaSource));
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

    /// <summary>Queues a job keyed <c>photo:{key}</c>, or by <paramref name="key"/> as it is with <paramref name="raw"/>.</summary>
    private static async Task AddAsync(
        WallTestHarness h,
        Guid wallId,
        string? key,
        GpuJobStatus status,
        DateTimeOffset created,
        double progress = 0,
        DateTimeOffset? completed = null,
        string? error = null,
        string kind = RecognitionKinds.DetectHolds,
        DateTimeOffset? claimed = null,
        bool raw = false,
        string? stage = null)
    {
        const int runSeconds = 600;
        await using var db = h.CreateContext();
        var held = status is GpuJobStatus.Claimed or GpuJobStatus.Running;
        db.RecognitionJobs.Add(new RecognitionJob
        {
            Kind = kind,
            WallId = wallId,
            Status = status,
            InputSha256 = "x",
            CreatedAt = created,
            Progress = progress,
            CompletedAt = completed,
            Error = error,
            CallerKey = key is null || raw ? key : RecognitionPhotoScope.Prefix + key,
            Stage = stage,
            RunSeconds = runSeconds,
            RunDeadlineAt = held || completed is not null ? (claimed ?? created) + TimeSpan.FromSeconds(runSeconds) : null,
        });
        await db.SaveChangesAsync();
    }

    /// <summary>Succeeded photo jobs of the given service times (seconds), each queued <paramref name="queueWait"/> before it was claimed.</summary>
    private static async Task AddHistoryAsync(WallTestHarness h, TimeSpan queueWait, params int[] seconds)
    {
        foreach (var (service, index) in seconds.Select((s, i) => (s, i)))
        {
            var created = Now.AddDays(-3).AddMinutes(index);
            var claimed = created + queueWait;
            await AddAsync(
                h, h.WallId, $"old{index}", GpuJobStatus.Succeeded, created, completed: claimed.AddSeconds(service), claimed: claimed);
        }
    }

    private static async Task AddScanAsync(WallTestHarness h, GpuJobStatus status, DateTimeOffset claimed, DateTimeOffset? completed)
    {
        var capture = await CaptureTimelineTests.AddAsync(h, WallCaptureStatus.Succeeded);
        await using var db = h.CreateContext();
        db.GpuJobs.Add(new GpuJob
        {
            WallId = h.WallId,
            CaptureId = capture,
            GeometryModelId = Guid.NewGuid(),
            Kind = GpuJobKind.ProcessScan,
            Status = status,
            ClaimedAt = claimed,
            CompletedAt = completed,
            CreatedAt = claimed,
            BundlePath = "b",
            BundleSha256 = "s",
            PreparedPath = "p",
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
