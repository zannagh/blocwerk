// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.Scan;
using Blocwerk.Core.Capture.ScanImport;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Scan.Processing;

/// <summary>
/// A result with a point cloud: the import holds the scan's lock for its whole run and stores the cloud without taking it
/// again (it used to wait for itself forever), and the stuck-import sweep leaves a running import alone.
/// </summary>
public class ScanResultImportCloudTests
{
    private static readonly TimeSpan Deadline = TimeSpan.FromSeconds(60);

    [Fact]
    public async Task AResultWithACloud_IsImported_AndTheCloudKeptWithTheScan()
    {
        using var h = new WallTestHarness();
        using var s = await ScanImportScenario.CreateAsync(h);

        var outcome = await s.Service.UploadResultAsync(s.Wall.WallId, s.ScanId, s.ResultZip(WithCloud), CancellationToken.None).WaitAsync(Deadline);

        Assert.Equal(WallCaptureStatus.Imported, outcome.Status);
        await using var db = h.CreateContext();
        Assert.Equal(ScanStorage.PointCloudFile, await db.WallScans.IgnoreQueryFilters().Where(x => x.CaptureId == s.ScanId).Select(x => x.PointCloudPath).SingleAsync());
        Assert.True(File.Exists(new ScanStorage(s.Files).FilePath(s.ScanId, ScanStorage.PointCloudFile)));
    }

    [Fact]
    public async Task ASweepDuringTheImport_LeavesItRunning()
    {
        using var h = new WallTestHarness();
        using var s = await ScanImportScenario.CreateAsync(h);
        WallCaptureStatus? duringSweep = null;
        s.Actors.During = async () =>
        {
            await s.Queue.SweepAsync(CancellationToken.None);
            duringSweep = (await s.CaptureAsync()).Status;
        };

        var outcome = await s.Service.UploadResultAsync(s.Wall.WallId, s.ScanId, s.ResultZip(WithCloud), CancellationToken.None).WaitAsync(Deadline);

        Assert.Equal(WallCaptureStatus.Importing, duringSweep);
        Assert.Equal(WallCaptureStatus.Imported, outcome.Status);
    }

    private static void WithCloud(ScanResultZip zip) => zip.Files[ScanPointCloud.PipelineFile] = PlyFile.Cloud(40);
}
