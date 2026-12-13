// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Demo;

/// <summary>
/// The 3D view and the scan view come over by reference: the active model with its textures and scene, the live mesh
/// and the live panel's zoom, naming the same stored files, the zoom filed under the hash of the demo's cleaned photo.
/// An older model, a zoom made for another photo, who made a model and its notes stay behind.
/// </summary>
public sealed class DemoScanCopyTests
{
    [Fact]
    public async Task TheActiveModel_TheLiveMesh_AndTheLivePhotosZoom_AreCopiedByReference()
    {
        using var h = new WallTestHarness();
        var s = await DemoSourceScenario.SeedAsync(h);
        await SeedScanAsync(h, s);

        var result = await DemoSourceScenario.CopyAsync(h);

        await using var db = h.CreateContext();
        var model = await db.WallGeometryModels.SingleAsync(m => m.WallId == result.WallId);
        Assert.True(model.IsActive);
        Assert.Equal(("{\"facets\":[]}", null, null), (model.Json, model.Notes, model.CreatedByUserId));
        Assert.Equal("tex.jpg", (await db.WallGeometryTextures.SingleAsync(t => t.GeometryModelId == model.Id)).StoredPath);
        var splat = await db.WallGeometrySplats.SingleAsync(x => x.GeometryModelId == model.Id);
        Assert.Equal(("scene.spz", null), (splat.StoredPath, splat.UncleanedStoredPath));

        var mesh = await db.WallScanMeshes.SingleAsync(m => m.GeometryModelId == model.Id);
        Assert.Equal(["chunk.bwm", "mesh.webp"], (await db.WallScanFiles.Where(f => f.MeshId == mesh.Id).Select(f => f.StoredPath).ToListAsync()).Order());
        var panel = await db.WallPanels.SingleAsync(p => p.WallId == result.WallId);
        var zoom = await db.WallScanZooms.SingleAsync(z => z.Panel.WallId == result.WallId);
        Assert.Equal((panel.Id, model.Id), (zoom.PanelId, zoom.GeometryModelId));
        Assert.Equal(panel.PhotoSha256, zoom.PhotoSha256);
        Assert.Equal("tile.webp", (await db.WallScanFiles.SingleAsync(f => f.ZoomId == zoom.Id)).StoredPath);
    }

    [Fact]
    public async Task ARefresh_ReplacesTheScanRows_AndKeepsTheSourcesFiles()
    {
        using var h = new WallTestHarness();
        var s = await DemoSourceScenario.SeedAsync(h);
        await SeedScanAsync(h, s);
        var made = await DemoSourceScenario.CopyAsync(h);

        await DemoSourceScenario.RefreshAsync(h, made.WallId);

        await using var db = h.CreateContext();
        Assert.Equal(1, await db.WallGeometryModels.CountAsync(m => m.WallId == made.WallId));
        Assert.Equal(1, await db.WallScanZooms.CountAsync(z => z.Panel.WallId == made.WallId));
        Assert.Equal(1, await db.WallScanMeshes.CountAsync(m => m.GeometryModel.WallId == made.WallId));
        Assert.Equal(7, await db.WallScanFiles.CountAsync());
        Assert.Equal(2, await db.WallGeometryModels.CountAsync(m => m.WallId == h.WallId));
    }

    private static async Task SeedScanAsync(WallTestHarness h, DemoSourceScenario s)
    {
        await using var db = h.CreateContext();
        var panel = await db.WallPanels.SingleAsync(p => p.WallId == h.WallId);
        var old = new WallGeometryModel { WallId = h.WallId, Json = "{}", Source = "capture" };
        var active = new WallGeometryModel
        {
            WallId = h.WallId, Json = "{\"facets\":[]}", Source = "capture", IsActive = true, Notes = "Scanned with Ben",
            CreatedByUserId = s.Ben.Id,
        };
        db.WallGeometryModels.AddRange(old, active);
        db.WallGeometryTextures.Add(new WallGeometryTexture { GeometryModelId = active.Id, FacetId = "f0", StoredPath = "tex.jpg" });
        db.WallGeometrySplats.Add(new WallGeometrySplat
        {
            GeometryModelId = active.Id, StoredPath = "scene.spz", UncleanedStoredPath = "raw.spz", FrameJson = "{}",
        });
        var mesh = new WallScanMesh { GeometryModelId = active.Id, TextureWidth = 8, TextureHeight = 8 };
        var zoom = new WallScanZoom { PanelId = panel.Id, PhotoSha256 = panel.PhotoSha256!, GeometryModelId = active.Id, Width = 64, Height = 48, TileSize = 256 };
        var stale = new WallScanZoom { PanelId = panel.Id, PhotoSha256 = [1, 2, 3], Width = 64, Height = 48, TileSize = 256 };
        db.AddRange(mesh, zoom, stale);
        db.WallScanFiles.AddRange(
            File(WallScanFileKind.MeshChunk, "chunk.bwm", meshId: mesh.Id),
            File(WallScanFileKind.MeshTexture, "mesh.webp", meshId: mesh.Id),
            File(WallScanFileKind.Tile, "tile.webp", zoomId: zoom.Id),
            File(WallScanFileKind.Tile, "stale.webp", zoomId: stale.Id));
        await db.SaveChangesAsync();
    }

    private static WallScanFile File(WallScanFileKind kind, string path, Guid? meshId = null, Guid? zoomId = null) => new()
    {
        Kind = kind, StoredPath = path, ContentType = "application/octet-stream", MeshId = meshId, ZoomId = zoomId, Sha256 = [7],
    };
}
