// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture;
using Blocwerk.Core.Capture.Scan;
using Blocwerk.Core.Capture.ScanImport;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Tests.RealData;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SkiaSharp;

namespace Blocwerk.Core.Tests.Scan;

/// <summary>The experimental copy import keeps the scan's cleaned cloud with the scan, which is the source wall's.</summary>
public sealed class ScanPipelineImporterCloudTests : IDisposable
{
    private readonly string dir = Path.Combine(Path.GetTempPath(), "bwk-pipeline-cloud", Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(dir))
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task TheCopyImport_KeepsTheCloudWithTheSourceWallsScan()
    {
        using var h = new WallTestHarness();
        var (sourceId, scanId) = await SeedAsync(h);
        var settings = new BlocwerkSettings();
        settings.WallImage.StoragePath = Path.Combine(dir, "store");
        var files = new FileSystemCaptureFileStore(settings);
        var importer = new ScanPipelineImporter(
            h.DbContextFactory, files, h.HoldDetection, NullLogger<ScanPipelineImporter>.Instance, pointCloud: new ScanPointCloud(h.DbContextFactory, files));
        var cloud = PlyFile.Cloud(30);
        var root = Output(scanId, cloud);

        var result = await importer.ImportAsync(new ScanImportRequest(sourceId, root, "scan", Detect: false, UseRenders: false), CancellationToken.None);

        Assert.NotEqual(sourceId, result.WallId);
        Assert.Equal(cloud, await File.ReadAllBytesAsync(new ScanStorage(files).FilePath(scanId, ScanStorage.PointCloudFile)));
        await using var db = h.CreateContext();
        Assert.Equal(cloud.Length, (await db.WallScans.IgnoreQueryFilters().SingleAsync()).PointCloudBytes);
    }

    private static async Task<(Guid WallId, Guid ScanId)> SeedAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        db.Users.Add(h.Owner);
        var wall = new Wall { Name = "Attic", OwnerId = h.Owner.Id, Angle = 40, Photo = [1], PhotoContentType = "image/jpeg" };
        var capture = new WallCapture { WallId = wall.Id, CreatedByUserId = h.Owner.Id, Status = WallCaptureStatus.Succeeded };
        db.AddRange(wall, capture, new WallMember { WallId = wall.Id, UserId = h.Owner.Id, Role = WallRole.Admin });
        db.WallScans.Add(new WallScan { CaptureId = capture.Id, SchemaVersion = "blocwerk-scan/1", ManifestJson = "{}", ReceivedAt = DateTimeOffset.UtcNow });
        db.WallGeometryModels.Add(new WallGeometryModel { WallId = wall.Id, Json = AtticRealData.ModelJson, SchemaVersion = 1, Source = "test", IsActive = true });
        await db.SaveChangesAsync();
        return (wall.Id, capture.Id);
    }

    /// <summary>A pipeline output: the orthophoto of the Attic's small facet 4, the poses naming the scan, and the cloud.</summary>
    private string Output(Guid scanId, byte[] cloud)
    {
        var root = Path.Combine(dir, "out");
        Directory.CreateDirectory(Path.Combine(root, "ortho"));
        Directory.CreateDirectory(Path.Combine(root, "cloud"));
        using (var bitmap = new SKBitmap(1097, 454))
        {
            bitmap.Erase(SKColors.BurlyWood);
            using var data = SKImage.FromBitmap(bitmap).Encode(SKEncodedImageFormat.Jpeg, 80);
            File.WriteAllBytes(Path.Combine(root, "ortho", "facet-4.jpg"), data.ToArray());
        }

        File.WriteAllText(Path.Combine(root, "poses.json"), $$"""{"scanId": "{{scanId}}", "frames": []}""");
        File.WriteAllBytes(Path.Combine(root, ScanPointCloud.PipelineFile), cloud);
        return root;
    }
}
