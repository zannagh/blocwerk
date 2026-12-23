// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.Scan;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Runners;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Scan.Runners;

/// <summary>
/// The scan file routes re-check the runner on every call: a revoked runner, or an installation runner whose owner is no
/// longer a site admin, reads nothing more and the job waits again. A listed file missing on the server, or a scan
/// removed while its job runs, fails the job.
/// </summary>
public class ScanRunnerAccessTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Theory]
    [InlineData("revoked")]
    [InlineData("demoted")]
    public async Task ARunnerThatMayNoLongerProcessTheScan_ReadsNoMoreFiles_AndTheJobWaitsAgain(string change)
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var runners = await ScanRunnerSet.CreateAsync(f, "none");
        var runner = runners["installation"];
        var job = await ScanJobSeed.AddAsync(f, h.WallId);
        Assert.Equal(job.Id, (await f.Queue.TryClaimAsync(runner, null, None))?.Id);
        Assert.Equal(RunnerJobOutcome.Ok, (await f.Queue.ScanFileForRunnerAsync(runner, job.Id, ScanJobSeed.Video, None)).Outcome);
        await using (var db = h.CreateContext())
        {
            if (change == "revoked")
            {
                await db.GpuRunners.Where(r => r.Id == runner.Id).ExecuteUpdateAsync(s => s.SetProperty(r => r.RevokedAt, DateTimeOffset.UtcNow));
            }
            else
            {
                await db.Users.Where(u => u.Id == runner.OwnerUserId).ExecuteUpdateAsync(s => s.SetProperty(u => u.Role, IdentityRole.User));
            }
        }

        var file = await f.Queue.ScanFileForRunnerAsync(runner, job.Id, ScanJobSeed.Video, None);
        var listing = await f.Queue.ScanListingForRunnerAsync(runner, job.Id, None);

        Assert.Equal((RunnerJobOutcome.Gone, (string?)null), (file.Outcome, file.Path));
        Assert.Null(listing.Listing);
        Assert.Equal(GpuJobStatus.Queued, (await JobAsync(h, job.Id)).Status);
        Assert.Equal(WallCaptureStatus.ProcessingQueued, await ScanJobSeed.ScanStatusAsync(h, job.CaptureId));
    }

    [Fact]
    public async Task AListedFileMissingOnTheServer_FailsTheJob_AndTheRunnerOverviewNamesIt()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var runners = await ScanRunnerSet.CreateAsync(f, "online");
        var job = await ScanJobSeed.AddAsync(f, h.WallId);
        await f.Queue.TryClaimAsync(runners["own"], null, None);
        File.Delete(new ScanStorage(f.Files).FilePath(job.CaptureId, ScanJobSeed.Depth));

        var (outcome, path, _) = await f.Queue.ScanFileForRunnerAsync(runners["own"], job.Id, ScanJobSeed.Depth, None);

        Assert.Equal((RunnerJobOutcome.Over, (string?)null), (outcome, path));
        var failed = await JobAsync(h, job.Id);
        Assert.Equal((GpuJobStatus.Failed, RunnerFailureWords.FileMissing), (failed.Status, failed.Error));
        await using var db = h.CreateContext();
        Assert.Contains(ScanJobSeed.Depth, (await db.GpuRunnerFailures.SingleAsync()).Reason, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AScanRemovedWhileItsJobRuns_EndsTheJob_AndListsNoEmptyManifest()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var runners = await ScanRunnerSet.CreateAsync(f, "online");
        var job = await ScanJobSeed.AddAsync(f, h.WallId);
        await f.Queue.TryClaimAsync(runners["own"], null, None);
        await using (var db = h.CreateContext())
        {
            await db.WallScans.IgnoreQueryFilters().Where(s => s.CaptureId == job.CaptureId).ExecuteDeleteAsync();
        }

        var (outcome, listing) = await f.Queue.ScanListingForRunnerAsync(runners["own"], job.Id, None);
        var manifest = await f.Queue.ScanManifestForRunnerAsync(runners["own"], job.Id, None);

        Assert.Equal((RunnerJobOutcome.Over, (RunnerScanListing?)null), (outcome, listing));
        Assert.Equal((RunnerJobOutcome.Over, (string?)null), (manifest.Outcome, manifest.Manifest));
        Assert.Equal(GpuJobStatus.Failed, (await JobAsync(h, job.Id)).Status);
    }

    private static async Task<GpuJob> JobAsync(WallTestHarness h, Guid jobId)
    {
        await using var db = h.CreateContext();
        return await db.GpuJobs.IgnoreQueryFilters().AsNoTracking().FirstAsync(j => j.Id == jobId);
    }
}
