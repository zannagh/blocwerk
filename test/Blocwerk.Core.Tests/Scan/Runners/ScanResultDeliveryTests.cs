// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Tests.Scan.Processing;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Scan.Runners;

/// <summary>
/// A runner's delivered result after a restart: the sweep offers it to the import again while its scan still waits on the
/// job, and leaves it for Retry once the scan failed; the import of a runner's delivery skips a failed scan.
/// </summary>
public class ScanResultDeliveryTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Fact]
    public async Task ADeliveredResultWhoseOfferWasLost_IsOfferedAgainByTheSweep()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var job = await DeliveredAsync(h, f);

        await f.Queue.SweepAsync(None);

        using var wait = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await using var offered = f.ScanResults.ReadAllAsync(wait.Token).GetAsyncEnumerator(wait.Token);
        Assert.True(await offered.MoveNextAsync());
        Assert.Equal(job.Id, offered.Current);
    }

    [Fact]
    public async Task ADeliveredResultOfAFailedScan_IsLeftForRetry()
    {
        using var h = new WallTestHarness();
        using var f = await RunnerFixture.CreateAsync(h);
        var job = await DeliveredAsync(h, f);
        await using (var db = h.CreateContext())
        {
            await db.WallCaptures.IgnoreQueryFilters().Where(c => c.Id == job.CaptureId)
                .ExecuteUpdateAsync(s => s.SetProperty(c => c.Status, WallCaptureStatus.ProcessingFailed));
        }

        await f.Queue.SweepAsync(None);

        await using var check = h.CreateContext();
        Assert.Null(await check.GpuJobs.IgnoreQueryFilters().Where(j => j.Id == job.Id).Select(j => j.LeaseExpiresAt).FirstAsync());
    }

    [Fact]
    public async Task TheImportOfARunnersDelivery_SkipsAFailedScan()
    {
        using var h = new WallTestHarness();
        using var s = await ScanImportScenario.CreateAsync(h);
        await using var zip = new MemoryStream();
        await using (var result = s.ResultZip())
        {
            await result.CopyToAsync(zip);
        }

        var stored = await s.Files.SaveAsync(zip.ToArray(), ".zip", None);
        Assert.True(await s.Queue.TakeScanResultAsync(s.JobId, stored, zip.Length, None));
        await using (var db = h.CreateContext())
        {
            await db.WallCaptures.IgnoreQueryFilters().Where(c => c.Id == s.ScanId)
                .ExecuteUpdateAsync(x => x.SetProperty(c => c.Status, WallCaptureStatus.ProcessingFailed));
        }

        var outcome = await s.Importer.ImportAsync(s.JobId, None);

        Assert.Equal(WallCaptureStatus.ProcessingFailed, outcome.Status);
        Assert.Null((await s.JobAsync()).InstalledAt);
        Assert.Equal(WallCaptureStatus.ProcessingFailed, (await s.CaptureAsync()).Status);
    }

    /// <summary>A scan job its own runner claimed and delivered, whose hand-off to the import was lost (a restart).</summary>
    private static async Task<GpuJob> DeliveredAsync(WallTestHarness h, RunnerFixture f)
    {
        var runners = await ScanRunnerSet.CreateAsync(f, "online");
        var job = await ScanJobSeed.AddAsync(f, h.WallId);
        Assert.Equal(job.Id, (await f.Queue.TryClaimAsync(runners["own"], null, None))?.Id);
        var stored = await f.Files.SaveAsync([1, 2, 3], ".zip", None);
        var now = f.Clock.GetUtcNow();
        await using var db = h.CreateContext();
        await db.GpuJobs.Where(j => j.Id == job.Id).ExecuteUpdateAsync(
            s => s.SetProperty(j => j.Status, GpuJobStatus.Succeeded)
                .SetProperty(j => j.ResultPath, stored)
                .SetProperty(j => j.CompletedAt, now)
                .SetProperty(j => j.LeaseExpiresAt, now - TimeSpan.FromMinutes(1)));
        Assert.Equal(WallCaptureStatus.Processing, await ScanJobSeed.ScanStatusAsync(h, job.CaptureId));
        return job;
    }
}
