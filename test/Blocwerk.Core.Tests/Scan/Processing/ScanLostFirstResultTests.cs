// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.Scan.Processing;
using Blocwerk.Core.Capture.Scan;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Refresh;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.Scan.Processing;

/// <summary>The first model is confirmed and the result is lost before the wall got its photos and holds.</summary>
public sealed class ScanLostFirstResultTests
{
    [Fact]
    public async Task Retry_MakesTheFirstModelAgain_AndTheWallIsMade()
    {
        using var h = new WallTestHarness();
        using var s = await FirstScanScenario.CreateAsync(h);
        await s.ProposeAsync();
        var lost = await s.Scan.JobAsync();
        File.Delete(s.Scan.Files.ResolvePhysicalPath(lost.ResultPath!)!);
        Assert.Equal(WallCaptureStatus.ProcessingFailed, (await s.ConfirmAsync()).Status);

        await s.Scan.Service.StartAsync(s.WallId, s.Scan.ScanId, null, CancellationToken.None);
        var again = ScanResultZip.Pipeline(new ScanJobFiles(s.Scan.Files).Read(await s.Scan.JobAsync()));
        var zip = again.Write(Path.Combine(Path.GetDirectoryName(s.Scan.Files.ResolvePhysicalPath(lost.BundlePath)!)!, "second.zip"));
        await s.Scan.Service.UploadResultAsync(s.WallId, s.Scan.ScanId, File.OpenRead(zip), CancellationToken.None);

        Assert.True(new ScanJobFiles(s.Scan.Files).Read(await s.Scan.JobAsync()).IsCreate);
        Assert.Equal(WallCaptureStatus.ModelProposed, (await s.Scan.CaptureAsync()).Status);
        await s.ConfirmAsync();
        var run = await s.WorkAsync((await s.RunAsync()).Id);
        Assert.True(run.Status == WallRefreshStatus.Done, run.Error);
        Assert.Equal((22, 1), ((await s.LiveHoldsAsync()).Count, (await s.WallAsync()).CurrentGeneration));
    }

    [Fact]
    public async Task RetryWithCreatingSwitchedOff_KeepsTheConfirmedModel()
    {
        using var h = new WallTestHarness();
        using var s = await FirstScanScenario.CreateAsync(h);
        await s.ProposeAsync();
        File.Delete(s.Scan.Files.ResolvePhysicalPath((await s.Scan.JobAsync()).ResultPath!)!);
        await s.ConfirmAsync();
        var confirmed = await ActiveModelAsync(h, s.WallId);
        var lastJob = (await s.Scan.JobAsync()).Id;
        var switchedOff = new WallScanProcessService(
            h.DbContextFactory, h.CurrentUser, s.Scan.Files, s.Scan.Queue, NullLogger<WallScanProcessService>.Instance,
            uploadOptions: new ScanUploadOptions { CreateEnabled = false }, resultImporter: s.Scan.Importer);

        await Assert.ThrowsAsync<ScanUploadException>(
            () => switchedOff.StartAsync(s.WallId, s.Scan.ScanId, null, CancellationToken.None));

        Assert.NotNull(confirmed);
        Assert.Equal(confirmed, await ActiveModelAsync(h, s.WallId));
        Assert.Equal(lastJob, (await s.Scan.JobAsync()).Id);      // no job was added
    }

    [Fact]
    public async Task AnotherScan_LeavesTheConfirmedModel()
    {
        using var h = new WallTestHarness();
        using var s = await FirstScanScenario.CreateAsync(h);
        await s.ProposeAsync();
        File.Delete(s.Scan.Files.ResolvePhysicalPath((await s.Scan.JobAsync()).ResultPath!)!);
        await s.ConfirmAsync();
        var confirmed = await ActiveModelAsync(h, s.WallId);
        var other = await CopyOfTheScanAsync(h, s.Scan.ScanId);

        await Assert.ThrowsAsync<ScanUploadException>(() => s.Scan.Service.StartAsync(s.WallId, other, null, CancellationToken.None));

        Assert.Equal(confirmed, await ActiveModelAsync(h, s.WallId));
    }

    [Fact]
    public async Task OtherPhotosWhileTheResultIsKept_LeaveTheConfirmedModel()
    {
        using var h = new WallTestHarness();
        using var s = await FirstScanScenario.CreateAsync(h);
        await s.ProposeAsync();
        s.Scan.Actors.During = () => throw new InvalidOperationException("stopped");
        Assert.Equal(WallCaptureStatus.ProcessingFailed, (await s.ConfirmAsync()).Status);
        s.Scan.Actors.During = null;
        var confirmed = await ActiveModelAsync(h, s.WallId);
        var kept = (await s.Scan.JobAsync()).Id;
        ScanPanelPhoto[] leftOnly = [new(ScanImportScenario.Photo, 0, 0)];

        await Assert.ThrowsAsync<ScanUploadException>(
            () => s.Scan.Service.StartAsync(s.WallId, s.Scan.ScanId, leftOnly, CancellationToken.None));

        Assert.NotNull(confirmed);
        Assert.Equal(confirmed, await ActiveModelAsync(h, s.WallId));
        Assert.Equal(kept, await s.Scan.Service.StartAsync(s.WallId, s.Scan.ScanId, null, CancellationToken.None));
    }

    // A second scan of the same wall with the same files.
    private static async Task<Guid> CopyOfTheScanAsync(WallTestHarness h, Guid scanId)
    {
        await using var db = h.CreateContext();
        var capture = await db.WallCaptures.IgnoreQueryFilters().AsNoTracking().FirstAsync(c => c.Id == scanId);
        var scan = await db.WallScans.IgnoreQueryFilters().AsNoTracking().FirstAsync(x => x.CaptureId == scanId);
        var id = Guid.NewGuid();
        (capture.Id, capture.Status, capture.Error) = (id, WallCaptureStatus.Received, null);
        (scan.CaptureId, scan.ManifestJson) = (id, scan.ManifestJson.Replace(scanId.ToString(), id.ToString()));
        db.WallCaptures.Add(capture);
        db.WallScans.Add(scan);
        await db.SaveChangesAsync();
        return id;
    }

    private static async Task<Guid?> ActiveModelAsync(WallTestHarness h, Guid wallId)
    {
        await using var db = h.DbContextFactory.CreateDbContext();
        db.CurrentUserId = h.Owner.Id;
        return (await db.WallGeometryModels.AsNoTracking().FirstOrDefaultAsync(m => m.WallId == wallId && m.IsActive))?.Id;
    }
}
