// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.Scan;
using Blocwerk.Core.Capture.Scan.Processing;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Scan.Processing;

/// <summary>
/// An imported scan is processed again only when its update was discarded: the kept result is imported anew. An applied
/// update would stack a second generation from the same scan, and an open one is finished first.
/// </summary>
public class ScanReimportTests
{
    private static readonly CancellationToken None = CancellationToken.None;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AScanWhoseUpdateWasDiscarded_ImportsItsKeptResultAgain(bool runRecorded)
    {
        using var h = new WallTestHarness();
        using var s = await ScanImportScenario.CreateAsync(h);
        var first = (await s.Service.UploadResultAsync(s.Wall.WallId, s.ScanId, s.ResultZip(), None)).RefreshId!.Value;
        await DiscardAsync(h, s, first);
        if (!runRecorded)
        {
            // An import from before the run was recorded: found as the wall's first run after the result arrived.
            File.Delete(Path.Combine(new ScanStorage(s.Files).Folder(s.ScanId), "derived", "jobs", $"{s.JobId:N}.run"));
        }

        Assert.Equal(s.JobId, await s.Service.StartAsync(s.Wall.WallId, s.ScanId, null, None));

        Assert.Equal(WallCaptureStatus.Imported, (await s.CaptureAsync()).Status);
        Assert.NotNull((await s.JobAsync()).InstalledAt);
        var again = new ScanJobFiles(s.Files).RecordedRun(s.ScanId, s.JobId);
        Assert.NotNull(again);
        Assert.NotEqual(first, again);
        Assert.Equal(2, s.Actors.Users.Count);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AKeptResult_IsImportedAgain_ForTheSameChosenPhotos(bool beforeTheNumbers)
    {
        using var h = new WallTestHarness();
        using var s = await ScanImportScenario.CreateAsync(h);
        if (beforeTheNumbers)
        {
            s.NameThePhotoAsUploaded();
        }

        var first = (await s.Service.UploadResultAsync(s.Wall.WallId, s.ScanId, s.ResultZip(), None)).RefreshId!.Value;
        await DiscardAsync(h, s, first);

        Assert.Equal(s.JobId, await s.Service.StartAsync(s.Wall.WallId, s.ScanId, [new ScanPanelPhoto(ScanImportScenario.Photo, 0, 0)], None));
        Assert.Equal(WallCaptureStatus.Imported, (await s.CaptureAsync()).Status);
    }

    [Fact]
    public async Task AScanWhoseUpdateWasApplied_IsRefused()
    {
        using var h = new WallTestHarness();
        using var s = await ScanImportScenario.CreateAsync(h);
        var run = (await s.Service.UploadResultAsync(s.Wall.WallId, s.ScanId, s.ResultZip(), None)).RefreshId!.Value;
        await SetRunAsync(h, run, WallRefreshStatus.Done);

        var refused = await Assert.ThrowsAsync<ScanUploadException>(() => s.Service.StartAsync(s.Wall.WallId, s.ScanId, null, None));

        Assert.Equal((ScanUploadException.Conflict, WallScanProcessService.AppliedRefusal), (refused.StatusCode, refused.Message));
        Assert.Equal(WallCaptureStatus.Imported, (await s.CaptureAsync()).Status);
        Assert.Single(s.Actors.Users);
    }

    [Fact]
    public async Task AScanWhoseUpdateIsStillOpen_IsRefused()
    {
        using var h = new WallTestHarness();
        using var s = await ScanImportScenario.CreateAsync(h);
        await s.Service.UploadResultAsync(s.Wall.WallId, s.ScanId, s.ResultZip(), None);

        var refused = await Assert.ThrowsAsync<ScanUploadException>(() => s.Service.StartAsync(s.Wall.WallId, s.ScanId, null, None));

        Assert.Equal(WallScanProcessService.OpenRefusal, refused.Message);
        Assert.Equal(WallScanProcessService.OpenRefusal, (await s.Service.GetInfoAsync(s.Wall.WallId, s.ScanId, None)).Blocked);
    }

    [Fact]
    public async Task APhotoUpdateDiscardedBetweenResultAndImport_IsNotTakenForTheScansRun()
    {
        using var h = new WallTestHarness();
        using var s = await ScanImportScenario.CreateAsync(h);
        var run = (await s.Service.UploadResultAsync(s.Wall.WallId, s.ScanId, s.ResultZip(), None)).RefreshId!.Value;
        await SetRunAsync(h, run, WallRefreshStatus.Done);
        var arrived = (await s.JobAsync()).CompletedAt!.Value;
        await using (var db = h.CreateContext())
        {
            // A panels + 3D update opened and discarded when the result arrived (its own capture: never a scan's run), and
            // a panels-only one before it (no capture, like a scan's run, but older): neither is the scan's run.
            var capture = new WallCapture { WallId = s.Wall.WallId, CreatedByUserId = h.Owner.Id, Status = WallCaptureStatus.Draft };
            db.WallCaptures.Add(capture);
            db.WallRefreshes.Add(new WallRefresh
            {
                WallId = s.Wall.WallId, CreatedByUserId = h.Owner.Id, Status = WallRefreshStatus.Discarded, CreatedAt = arrived, CaptureId = capture.Id,
            });
            db.WallRefreshes.Add(new WallRefresh
            {
                WallId = s.Wall.WallId, CreatedByUserId = h.Owner.Id, Status = WallRefreshStatus.Discarded, CreatedAt = arrived.AddMinutes(-1),
            });
            await db.SaveChangesAsync();
        }

        // An import from before the run was recorded: the run must be the scan's (applied), not the discarded photo update.
        File.Delete(Path.Combine(new ScanStorage(s.Files).Folder(s.ScanId), "derived", "jobs", $"{s.JobId:N}.run"));
        var refused = await Assert.ThrowsAsync<ScanUploadException>(() => s.Service.StartAsync(s.Wall.WallId, s.ScanId, null, None));

        Assert.Equal(WallScanProcessService.AppliedRefusal, refused.Message);
    }

    [Theory]
    [InlineData(WallRefreshStatus.Done, false)]
    [InlineData(WallRefreshStatus.Discarded, true)]
    public async Task AnImportedScanWhoseResultNoLongerFits_StartsANewRun_OnlyWhenItsUpdateWasDiscarded(WallRefreshStatus run, bool newRun)
    {
        using var h = new WallTestHarness();
        using var s = await ScanImportScenario.CreateAsync(h);
        var refresh = (await s.Service.UploadResultAsync(s.Wall.WallId, s.ScanId, s.ResultZip(), None)).RefreshId!.Value;
        if (run == WallRefreshStatus.Discarded)
        {
            await DiscardAsync(h, s, refresh);
        }
        else
        {
            await SetRunAsync(h, refresh, run);
        }

        // The wall's model changed since: the kept result no longer fits, so processing means a new run on the PC.
        await using (var db = h.CreateContext())
        {
            await db.WallGeometryModels.IgnoreQueryFilters().Where(m => m.WallId == s.Wall.WallId).ExecuteUpdateAsync(x => x.SetProperty(m => m.Json, ScanImportScenario.ModelWithFacet + " "));
        }

        var start = () => s.Service.StartAsync(s.Wall.WallId, s.ScanId, null, None);

        if (newRun)
        {
            Assert.NotEqual(s.JobId, await start());
            Assert.Equal(WallCaptureStatus.ProcessingQueued, (await s.CaptureAsync()).Status);
        }
        else
        {
            Assert.Equal(WallScanProcessService.AppliedRefusal, (await Assert.ThrowsAsync<ScanUploadException>(start)).Message);
            Assert.Equal(s.JobId, (await s.JobAsync()).Id);
        }
    }

    [Fact]
    public async Task AScanWhoseUpdateReallyFailed_ImportsItsKeptResultAgain()
    {
        using var h = new WallTestHarness();
        using var s = await ScanImportScenario.CreateAsync(h);
        var line = new ScanLineScenario(h, s);
        var run = await line.ImportAsync();
        await line.FailAsync(run);

        Assert.Equal(s.JobId, await s.Service.StartAsync(s.Wall.WallId, s.ScanId, null, None));

        Assert.Equal(WallCaptureStatus.Imported, (await s.CaptureAsync()).Status);
        Assert.NotEqual(run, new ScanJobFiles(s.Files).RecordedRun(s.ScanId, s.JobId));
    }

    [Fact]
    public async Task OtherPhotos_DoNotReimportTheKeptResult_TheyNeedANewRun()
    {
        using var h = new WallTestHarness();
        using var s = await ScanImportScenario.CreateAsync(h);
        var run = (await s.Service.UploadResultAsync(s.Wall.WallId, s.ScanId, s.ResultZip(), None)).RefreshId!.Value;
        await DiscardAsync(h, s, run);

        // The photo on another panel than the job's: the kept result does not fit, so this is a new run, refused here only
        // because the wall has no such panel (the check a new run makes).
        var refused = await Assert.ThrowsAsync<ScanUploadException>(
            () => s.Service.StartAsync(s.Wall.WallId, s.ScanId, [new ScanPanelPhoto(ScanImportScenario.Photo, 1, 0)], None));

        Assert.StartsWith("Panel (1, 0) of photos/IMG_A.heic is not one of the wall's panels", refused.Message);
        Assert.Single(s.Actors.Users);
    }

    [Fact]
    public async Task AnOlderImportWhoseJobWasNeverMarkedInstalled_HasNoRunToGoBy_AndIsRefused()
    {
        using var h = new WallTestHarness();
        using var s = await ScanImportScenario.CreateAsync(h);
        var run = (await s.Service.UploadResultAsync(s.Wall.WallId, s.ScanId, s.ResultZip(), None)).RefreshId!.Value;
        await DiscardAsync(h, s, run);
        File.Delete(Path.Combine(new ScanStorage(s.Files).Folder(s.ScanId), "derived", "jobs", $"{s.JobId:N}.run"));
        await using (var db = h.CreateContext())
        {
            await db.GpuJobs.IgnoreQueryFilters().Where(j => j.Id == s.JobId).ExecuteUpdateAsync(x => x.SetProperty(j => j.InstalledAt, (DateTimeOffset?)null));
        }

        var refused = await Assert.ThrowsAsync<ScanUploadException>(() => s.Service.StartAsync(s.Wall.WallId, s.ScanId, null, None));

        Assert.Equal(WallScanProcessService.UnknownRunRefusal, refused.Message);
    }

    /// <summary>What "Discard this update" does: the staged update goes, the run is marked discarded.</summary>
    private static async Task DiscardAsync(WallTestHarness h, ScanImportScenario s, Guid run)
    {
        await s.Wall.Service.DiscardAsync(s.Wall.WallId);
        await SetRunAsync(h, run, WallRefreshStatus.Discarded);
    }

    private static async Task SetRunAsync(WallTestHarness h, Guid run, WallRefreshStatus status)
    {
        await using var db = h.CreateContext();
        await db.WallRefreshes.IgnoreQueryFilters().Where(r => r.Id == run).ExecuteUpdateAsync(x => x.SetProperty(r => r.Status, status));
    }
}
