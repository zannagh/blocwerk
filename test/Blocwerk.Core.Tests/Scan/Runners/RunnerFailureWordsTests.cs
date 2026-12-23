// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Runners;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Scan.Runners;

/// <summary>What a runner says about its failure stays with the runner; the wall's pages get our own words.</summary>
public sealed class RunnerFailureWordsTests
{
    private const string Raw = "/home/me/scans/8f2c/out/dense/colmap.log";

    [Theory]
    [InlineData("sfm: [sfm] 3 cameras in " + Raw, false, RunnerFailureWords.TooFewPositions)]
    [InlineData("poses: only 4 usable keyframes: SfM failed", false, RunnerFailureWords.TooFewPositions)]
    [InlineData("facets: two walls in " + Raw, false, RunnerFailureWords.NoClearWall)]
    [InlineData("place: [place] refused, nothing placed: ICP fitness 0.31", false, RunnerFailureWords.DoesNotFit)]
    [InlineData("photos: IMG_1.jpg: PnP failed at every starting focal length", true, RunnerFailureWords.PhotoNotPlaced)]
    [InlineData("photos: IMG_1.jpg: only 7 photo-mesh correspondences", true, RunnerFailureWords.PhotoNotPlaced)]
    [InlineData("the scan's files are of scan 1, the job's is 2", false, "the 3D runner stopped with an error while it processed the scan")]
    [InlineData("dense: out of memory in " + Raw, false, "the 3D runner stopped with an error while it processed the scan")]
    [InlineData(null, false, "the 3D runner stopped with an error while it processed the scan")]
    [InlineData("sfm: colmap exited with 1: " + Raw, true, "the 3D runner stopped with an error while it processed the scan")]
    [InlineData("photos: [Errno 28] No space left on device: " + Raw, true, "the 3D runner stopped with an error while it processed the scan")]
    public void AScansFailure_IsPickedByItsStage(string? reason, bool retryable, string words) =>
        Assert.Equal(words, RunnerFailureWords.For(GpuJobKind.ProcessScan, new RunnerFailure(reason, retryable), paused: false));

    [Fact]
    public void NoKindOfJob_AndNoWayToGiveUp_ShowsTheRunnersText()
    {
        RunnerFailure[] failures =
        [
            new(Raw, true), new(Raw, false), new("sfm: " + Raw, false), new("photos: PnP failed " + Raw, true),
            new(Raw, true, Shutdown: true), new(Raw, true, Unreachable: true), new(Raw, true, Shutdown: true, Pause: true),
        ];
        foreach (var kind in Enum.GetValues<GpuJobKind>())
        {
            Assert.All(failures, f => Assert.DoesNotContain("/home", RunnerFailureWords.For(kind, f, f.Pause), StringComparison.Ordinal));
        }
    }

    [Fact]
    public async Task AFailedScan_ShowsOurWords_AndTheRunnerOverviewKeepsItsOwn()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var runners = await ScanRunnerSet.CreateAsync(f, "online");
        var job = await ScanJobSeed.AddAsync(f, h.WallId);
        await f.Queue.TryClaimAsync(runners["own"], null, CancellationToken.None);

        await f.Queue.FailAsync(runners["own"], job.Id, new RunnerFailure("sfm: " + Raw, Retryable: false), CancellationToken.None);

        await using var db = h.CreateContext();
        var scan = await db.WallCaptures.SingleAsync(c => c.Id == job.CaptureId);
        Assert.Equal((WallCaptureStatus.ProcessingFailed, RunnerFailureWords.TooFewPositions), (scan.Status, scan.Error));
        Assert.DoesNotContain("/home", scan.Stage, StringComparison.Ordinal);
        Assert.Equal(RunnerFailureWords.TooFewPositions, (await db.GpuJobs.SingleAsync(j => j.Id == job.Id)).Error);
        Assert.Equal("sfm: " + Raw, (await db.GpuRunnerFailures.SingleAsync()).Reason);
    }
}
