// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture;
using Blocwerk.Core.Capture.Scan;
using Blocwerk.Core.Capture.ScanImport;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Refresh;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.ScanCarry;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Scan;

/// <summary>The whole scan update with a cleaned cloud: kept with the scan, or refusing the update before anything is staged.</summary>
public sealed class ScanUpdateImporterCloudTests : IDisposable
{
    private readonly string dir = Path.Combine(Path.GetTempPath(), "bwk-scan-update-cloud", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(dir))
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheCloud_IsKeptWithTheScan_OrABrokenOneRefusesTheUpdate(bool good)
    {
        using var h = new WallTestHarness();
        var w = await ScanUpdateWall.SeedAsync(h);
        var scanId = await AddScanAsync(h, w.WallId);
        var settings = new BlocwerkSettings();
        settings.WallImage.StoragePath = Path.Combine(dir, "store");
        var files = new FileSystemCaptureFileStore(settings);
        var importer = new ScanUpdateImporter(
            h.DbContextFactory, new WallRefreshQueue(), new Capture.ScanImport.Viewer.ScanViewerImporter(h.DbContextFactory, files), new ScanPointCloud(h.DbContextFactory, files));
        var root = Pipeline(scanId, good ? PlyFile.Cloud(40) : PlyFile.Cloud(40)[..^3]);
        var positions = new Dictionary<string, (int Col, int Row)> { ["IMG_A"] = (0, 0) };

        var run = () => importer.ImportAsync(w.WallId, root, positions, w.Service, h.Owner.Id, CancellationToken.None);

        if (good)
        {
            await run();
        }
        else
        {
            await Assert.ThrowsAsync<UserFacingException>(run);
        }

        await using var db = h.CreateContext();
        Assert.Equal(good, await WallUpdateSessions.FindOpenAsync(db, w.WallId) is not null);
        Assert.Equal(good, (await db.WallScans.IgnoreQueryFilters().SingleAsync()).PointCloudPath == ScanStorage.PointCloudFile);
        Assert.Equal(good, File.Exists(new ScanStorage(files).FilePath(scanId, ScanStorage.PointCloudFile)));
    }

    private static async Task<Guid> AddScanAsync(WallTestHarness h, Guid wallId)
    {
        await using var db = h.CreateContext();
        var capture = new WallCapture { WallId = wallId, CreatedByUserId = h.Owner.Id, Status = WallCaptureStatus.Succeeded };
        db.WallCaptures.Add(capture);
        db.WallScans.Add(new WallScan { CaptureId = capture.Id, SchemaVersion = "blocwerk-scan/1", ManifestJson = "{}", ReceivedAt = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync();
        return capture.Id;
    }

    /// <summary>A pipeline output of the scan: one photo with its camera, the model's place, the poses and the cloud.</summary>
    private string Pipeline(Guid scanId, byte[] cloud)
    {
        var root = Path.Combine(dir, "out");
        foreach (var folder in new[] { "photos", "ortho", "cloud" })
        {
            Directory.CreateDirectory(Path.Combine(root, folder));
        }

        File.WriteAllBytes(Path.Combine(root, "photos", "IMG_A.jpg"), [4, 5, 6]);
        File.WriteAllText(Path.Combine(root, "photos", "photos.json"), """
            {"photos": {"IMG_A": {"camera": {"R": [1,0,0,0,1,0,0,0,1], "t": [0,0,3], "f": 1000, "cx": 1500, "cy": 1000,
              "k1": 0, "k2": 0, "width": 3000, "height": 2000}}}}
            """);
        File.WriteAllText(Path.Combine(root, "ortho", "facets-world.json"), """{"model_to_world": [[1,0,0,0],[0,1,0,0],[0,0,1,0],[0,0,0,1]]}""");
        File.WriteAllText(Path.Combine(root, "poses.json"), $$"""{"scanId": "{{scanId}}", "frames": []}""");
        File.WriteAllBytes(Path.Combine(root, ScanPointCloud.PipelineFile), cloud);
        return root;
    }
}
