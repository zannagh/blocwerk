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
