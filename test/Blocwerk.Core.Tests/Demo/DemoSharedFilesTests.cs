// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Assets;
using Blocwerk.Core.Capture;
using Blocwerk.Core.Capture.ScanImport;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services.ScanView.Transfer;
using Blocwerk.Core.Tests.ScanImport.Viewer;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.Demo;

/// <summary>
/// The demo shares the source's stored files, so what the source does with its own afterwards must leave the demo's in
/// place: a re-import that replaces the source's zoom keeps the files the demo still names, and the demo's 3D view finds
/// the scan mesh stored under the source model's id.
/// </summary>
public sealed class DemoSharedFilesTests
{
    private static readonly byte[] Photo = CaptureScenario.TinyJpeg(seed: 3);

    [Fact]
    public async Task APackageImportThatReplacesTheSourcesZoom_KeepsTheFilesTheDemoNames()
    {
        using var s = await AppliedAsync();
        var package = await ExportAsync(s);
        await ForgetScanViewAsync(s);
        var tile = await SourceZoomAsync(s);
        var demo = await DemoSourceScenario.CopyAsync(s.Harness, s.WallId);

        var report = await (await ServiceAsync(s)).ImportAsync(new MemoryStream(package), dryRun: false, default);

        Assert.True(report.Applied);
        Assert.Single(report.ReplacedZoomIds!);
        Assert.Equal([tile], await DemoFilesAsync(s, demo.WallId));
        Assert.Contains(tile, s.StoredFiles());
    }

    [Fact]
    public async Task ASecondViewerRunOnTheSource_KeepsTheFilesTheDemoNames()
    {
        using var s = await AppliedAsync();
        var demo = await DemoSourceScenario.CopyAsync(s.Harness, s.WallId);
        var named = await DemoFilesAsync(s, demo.WallId);
        Assert.NotEmpty(named);

        await s.StageAsync(Photo);
        await s.ImportAsync(new ViewerFolderBuilder(Photo).Write(s.Folder));
        await s.ImportAsync(new ViewerFolderBuilder(Photo).Write(s.Folder));

        Assert.Equal(named, await DemoFilesAsync(s, demo.WallId));
        Assert.All(named, f => Assert.Contains(f, s.StoredFiles()));
    }

    [Fact]
    public async Task TheDemosActiveScanModel_ShowsTheSourcesStoredMesh()
    {
        var storage = Path.Combine(Path.GetTempPath(), "bwk-demo-mesh", Guid.NewGuid().ToString("N"));
        try
        {
            using var h = new WallTestHarness();
            await DemoSourceScenario.SeedAsync(h);
            var settings = new BlocwerkSettings();
            settings.WallImage.StoragePath = storage;
            var files = new FileSystemCaptureFileStore(settings);
            var source = new WallGeometryModel { WallId = h.WallId, Json = "{\"facets\":[]}", Source = ScanPipelineImporter.Source, IsActive = true };
            await using (var seed = h.CreateContext())
            {
                seed.WallGeometryModels.Add(source);
                await seed.SaveChangesAsync();
            }

            var gltf = files.ResolvePhysicalPath(ScanMeshFiles.GltfName(source.Id))!;
            Directory.CreateDirectory(Path.GetDirectoryName(gltf)!);
            await File.WriteAllTextAsync(gltf, "{}");

            var demo = await DemoSourceScenario.CopyAsync(h);

            await using var db = h.CreateContext();
            var model = await db.WallGeometryModels.SingleAsync(m => m.WallId == demo.WallId);
            Assert.Equal(source.Id, await ScanMeshModels.StoredIdAsync(db, demo.WallId, model.Id, default));
            Assert.Equal(ScanMeshFiles.GltfUrl(demo.WallId, model.Id), await ScanMeshModels.ActiveGltfUrlAsync(db, files, demo.WallId, default));
            Assert.Null(await ScanMeshModels.StoredIdAsync(db, demo.WallId, source.Id, default));
        }
        finally
        {
            if (Directory.Exists(storage))
            {
                Directory.Delete(storage, recursive: true);
            }
        }
    }

    private static async Task<ScanViewerScenario> AppliedAsync()
    {
        var s = await ScanViewerScenario.CreateAsync();
        await s.StageAsync(Photo);
        await s.ImportAsync(new ViewerFolderBuilder(Photo).Write(s.Folder));
        await s.ApplyAsync();
        return s;
    }

    private static async Task<List<string>> DemoFilesAsync(ScanViewerScenario s, Guid demoId)
    {
        await using var db = s.Harness.CreateContext();
        var names = await db.WallScanFiles.Where(f => (f.Zoom != null && f.Zoom.Panel.WallId == demoId)
                                                     || (f.Mesh != null && f.Mesh.GeometryModel.WallId == demoId))
            .Select(f => f.StoredPath).ToListAsync();
        return [.. names.Order(StringComparer.Ordinal)];
    }

    private static async Task<byte[]> ExportAsync(ScanViewerScenario s)
    {
        using var zip = new MemoryStream();
        await (await ServiceAsync(s)).ExportAsync(s.WallId, zip, default);
        return zip.ToArray();
    }

    /// <summary>The source as a journal replay leaves it: the same panels, no scan view rows or files.</summary>
    private static async Task ForgetScanViewAsync(ScanViewerScenario s)
    {
        await using (var db = s.Harness.CreateContext())
        {
            db.WallScanZooms.RemoveRange(await db.WallScanZooms.ToListAsync());
            db.WallScanMeshes.RemoveRange(await db.WallScanMeshes.ToListAsync());
            await db.SaveChangesAsync();
        }

        s.StoredFiles().ForEach(s.Store.Delete);
    }

    /// <summary>A zoom the source made itself for its live photo, with one stored tile; returns the tile's stored name.</summary>
    private static async Task<string> SourceZoomAsync(ScanViewerScenario s)
    {
        var stored = await s.Store.SaveAsync([5, 5, 5], ".webp", default);
        await using var db = s.Harness.CreateContext();
        var panel = (await db.WallPanels.Where(p => p.WallId == s.WallId && p.Photo != null).ToListAsync()).OrderByDescending(p => p.Generation).First();
        var zoom = new WallScanZoom { PanelId = panel.Id, PhotoSha256 = panel.PhotoSha256!, Width = 4, Height = 4, TileSize = 4, FadeFrom = 1, FadeTo = 2 };
        db.WallScanZooms.Add(zoom);
        db.WallScanFiles.Add(new WallScanFile
        {
            Kind = WallScanFileKind.Tile, ZoomId = zoom.Id, Level = 1, StoredPath = stored, ContentType = "image/webp", SizeBytes = 3, Sha256 = [5],
        });
        await db.SaveChangesAsync();
        return stored;
    }

    private static async Task<ScanViewTransferService> ServiceAsync(ScanViewerScenario s)
    {
        var admin = new User { Identifier = $"admin-{Guid.NewGuid():N}@test", DisplayName = "Admin", Role = IdentityRole.Admin };
        await using (var db = s.Harness.CreateContext())
        {
            db.Users.Add(admin);
            await db.SaveChangesAsync();
        }

        var currentUser = Substitute.For<ICurrentUserService>();
        currentUser.GetCurrentUserAsync().Returns(_ => Task.FromResult(admin));
        return new ScanViewTransferService(s.Harness.RootContextFactory, currentUser, s.Store, NullLogger<ScanViewTransferService>.Instance);
    }
}
