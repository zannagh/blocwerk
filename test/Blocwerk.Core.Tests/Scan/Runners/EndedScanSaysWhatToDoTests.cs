// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.Scan;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Runners;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Scan.Runners;

/// <summary>A scan whose processing failed for good says what to do now, whatever ended its job.</summary>
public sealed class EndedScanSaysWhatToDoTests
{
    // A JPEG that says it goes on and does not: the place it was taken at cannot be looked for.
    private static readonly byte[] UnreadablePhoto = [0xFF, 0xD8, 0xFF, 0xE1, 0x40, 0x00, 1, 2, 3];

    private const string Hint = ". Retry processes the scan again";

    [Theory]
    [InlineData("error", "the 3D runner stopped with an error while it processed the scan" + Hint)]
    [InlineData("unknown", "the 3D runner stopped with an error while it processed the scan" + Hint)]
    [InlineData("shutdown", RunnerFailureWords.ShutDown + Hint)]
    [InlineData("paused", RunnerFailureWords.Paused + Hint)]
    [InlineData("unreachable", RunnerFailureWords.Unreachable + Hint)]
    [InlineData("silent", "the 3D runner stopped responding" + Hint)]
    [InlineData("too long", "the processing took longer than 1 h" + Hint)]
    [InlineData("scan", RunnerFailureWords.TooFewPositions)]
    [InlineData("photo", RunnerFailureWords.PhotoNotPlaced)]
    public async Task EveryWayToEnd_LeavesASentenceWithWhatToDo_AndNoneWhileTheJobIsQueuedAgain(string end, string words)
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h, new GpuRunnerOptions
        {
            ClaimWait = TimeSpan.Zero, MaxLostLeases = 1, MaxPauses = 0, ScanMaxJobDuration = TimeSpan.FromHours(1),
        });
        var runners = await ScanRunnerSet.CreateAsync(f, "online");
        var job = await ScanJobSeed.AddAsync(f, h.WallId);

        // More rounds than any budget has; a round that finds the job ended is the last.
        for (var round = 0; round < 30; round++)
        {
            await using (var db = h.CreateContext())
            {
                await db.GpuJobs.Where(j => j.Id == job.Id).ExecuteUpdateAsync(s => s.SetProperty(j => j.FailedRunnerIdsJson, (string?)null));
            }

            await f.Queue.TryClaimAsync(runners["own"], null, CancellationToken.None);
            await EndAsync(f, runners["own"], job.Id, end);
            var scan = await ScanAsync(h, job.CaptureId);
            if (scan.Status == WallCaptureStatus.ProcessingFailed)
            {
                Assert.Equal((words, "Processing failed: " + words), (scan.Error, scan.Stage));
                return;
            }

            Assert.DoesNotContain("Retry", scan.Stage ?? string.Empty, StringComparison.Ordinal);
        }

        Assert.Fail("the job never ended");
    }

    [Theory]
    [InlineData("photo", "Take that photo again and upload the scan with the new one.")]
    [InlineData("file", "a file of the scan is missing on the server. Upload the scan again")]
    [InlineData("removed", "the scan was removed from the server. Upload a new one")]
    public async Task WhereRetryCannotHelp_TheScanSaysWhatDoes(string end, string ending)
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var runners = await ScanRunnerSet.CreateAsync(f, "online");
        var job = await ScanJobSeed.AddAsync(f, h.WallId, photo: end == "photo" ? ("photos/IMG_7.JPG", UnreadablePhoto) : null);
        await f.Queue.TryClaimAsync(runners["own"], null, CancellationToken.None);
        if (end == "file")
        {
            File.Delete(new ScanStorage(f.Files).FilePath(job.CaptureId, ScanJobSeed.Depth));
        }
        else if (end == "removed")
        {
            await using var db = h.CreateContext();
            await db.WallScans.IgnoreQueryFilters().Where(s => s.CaptureId == job.CaptureId).ExecuteDeleteAsync();
        }

        await f.Queue.ScanFileForRunnerAsync(runners["own"], job.Id, ScanJobSeed.Depth, CancellationToken.None);
        await f.Queue.ScanListingForRunnerAsync(runners["own"], job.Id, CancellationToken.None);

        var scan = await ScanAsync(h, job.CaptureId);
        Assert.Equal(WallCaptureStatus.ProcessingFailed, scan.Status);
        Assert.EndsWith(ending, scan.Error, StringComparison.Ordinal);
        Assert.EndsWith(ending, scan.Stage, StringComparison.Ordinal);
        Assert.DoesNotContain("Retry", scan.Error + scan.Stage, StringComparison.Ordinal);
        Assert.DoesNotContain(ScanJobSeed.Depth, scan.Error + scan.Stage, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WithTheRunnersTurnedOff_RetryIsNotOffered()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h, new GpuRunnerOptions { ClaimWait = TimeSpan.Zero, Mode = GpuRunnerMode.Off });
        var job = await ScanJobSeed.AddAsync(f, h.WallId);

        await f.Queue.CancelAllActiveAsync("3D runners were turned off on this server", CancellationToken.None);

        var scan = await ScanAsync(h, job.CaptureId);
        Assert.Equal((WallCaptureStatus.ProcessingFailed, "3D runners were turned off on this server"), (scan.Status, scan.Error));
    }

    private static async Task EndAsync(RunnerFixture f, GpuRunner runner, Guid jobId, string end)
    {
        if (end is "silent" or "too long")
        {
            if (end == "too long")
            {
                await using var db = f.Harness.CreateContext();
                var claimed = f.Clock.GetUtcNow() - TimeSpan.FromHours(2);
                await db.GpuJobs.Where(j => j.Id == jobId).ExecuteUpdateAsync(s => s.SetProperty(j => j.ClaimedAt, claimed));
            }

            f.Clock.Advance(f.Options.Lease + TimeSpan.FromSeconds(1));
            await f.Queue.SweepAsync(CancellationToken.None);
            return;
        }

        await f.Queue.FailAsync(runner, jobId, end switch
        {
            "shutdown" => new RunnerFailure(null, true, Shutdown: true),
            "paused" => new RunnerFailure(null, true, Shutdown: true, Pause: true),
            "unreachable" => new RunnerFailure(null, true, Unreachable: true),
            "scan" => new RunnerFailure("sfm: 3 cameras", false),
            "photo" => new RunnerFailure("photos: IMG_1.jpg: PnP failed", true),
            "unknown" => new RunnerFailure("dense: something", false),
            _ => new RunnerFailure("sfm: colmap exited with 1", true),
        }, CancellationToken.None);
    }

    private static async Task<WallCapture> ScanAsync(WallTestHarness h, Guid scanId)
    {
        await using var db = h.CreateContext();
        return await db.WallCaptures.AsNoTracking().SingleAsync(c => c.Id == scanId);
    }
}
