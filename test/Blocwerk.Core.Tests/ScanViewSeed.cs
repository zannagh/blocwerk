// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Assets;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests;

/// <summary>Scan imagery on the fixture's panel: one tile, one mesh chunk and the mesh texture, with a usable camera.</summary>
internal static class ScanViewSeed
{
    public static readonly byte[] TileBytes = [31, 31, 31];
    public static readonly byte[] ChunkBytes = [32, 32];
    public static readonly byte[] TextureBytes = [33];

    public const string GoodFace = """[{"id":"0","errorPx":1.4,"outline":[[0,0],[2600,0],[2600,1300]]}]""";

    public static string CameraWith(string faces) =>
        $$"""{"f":1594.5,"cx":1300,"cy":650,"k1":0,"k2":0,"r":[1,0,0,0,1,0,0,0,1],"t":[0,0,3000],"faces":{{faces}}}""";

    /// <summary>Seeds the fixture's wall, then the scan imagery of its panel.</summary>
    public static async Task SeedAsync(AssetRouteFixture f)
    {
        await f.SeedAsync();
        await ChangeAsync(f, async db =>
        {
            var model = await db.WallGeometryModels.SingleAsync(m => m.WallId == f.Harness.WallId);

            var zoom = new WallScanZoom
            {
                PanelId = f.Seeded.PanelId, PhotoSha256 = ContentHash.Of(f.PanelBytes), GeometryModelId = model.Id,
                Width = 2600, Height = 1300, TileSize = 1536, FadeFrom = 1.5, FadeTo = 3,
                CameraJson = CameraWith(GoodFace),
            };
            var mesh = new WallScanMesh { GeometryModelId = model.Id, TextureWidth = 8, TextureHeight = 8 };
            db.AddRange(zoom, mesh);
            db.WallScanFiles.Add(await FileAsync(f, WallScanFileKind.Tile, TileBytes, "image/webp", zoom.Id, null, level: 2, col: 1));
            db.WallScanFiles.Add(await FileAsync(f, WallScanFileKind.MeshChunk, ChunkBytes, "application/octet-stream", null, mesh.Id, box: "[0,0,-50,500,500,120]"));
            db.WallScanFiles.Add(await FileAsync(f, WallScanFileKind.MeshTexture, TextureBytes, "image/jpeg", null, mesh.Id));
        });
    }

    /// <summary>Crops the seeded photo so that the seeded tile lies inside, one tile crosses the edge and one lies outside.</summary>
    public static Task CropAsync(AssetRouteFixture f, byte[] crosses, byte[] outside) => ChangeAsync(f, async db =>
    {
        var panel = await db.WallPanels.SingleAsync(p => p.Id == f.Seeded.PanelId);
        db.WallPanelCrops.Add(new WallPanelCrop
        {
            WallPanelId = panel.Id, OriginalPhoto = panel.Photo!, OriginalPhotoContentType = panel.PhotoContentType,
            Left = 0.25, Top = 0, Width = 0.55, Height = 1,
        });
        panel.Photo = [12, 45];
        var zoomId = await db.WallScanZooms.Select(z => z.Id).SingleAsync();
        db.WallScanFiles.Add(await TileAsync(f, zoomId, crosses, col: 0));
        db.WallScanFiles.Add(await TileAsync(f, zoomId, outside, col: 3));
    });

    /// <summary>One more close-up tile of a zoom.</summary>
    public static Task<WallScanFile> TileAsync(AssetRouteFixture f, Guid zoomId, byte[] bytes, int col) =>
        FileAsync(f, WallScanFileKind.Tile, bytes, "image/webp", zoomId, null, level: 2, col: col);

    /// <summary>Applies <paramref name="change"/> in a fresh context and saves it.</summary>
    public static async Task ChangeAsync(AssetRouteFixture f, Func<Data.BlocwerkDbContext, Task> change)
    {
        await using var db = f.Harness.CreateContext();
        await change(db);
        await db.SaveChangesAsync();
    }

    /// <summary>Adds a user with <paramref name="role"/> on the fixture's wall.</summary>
    public static async Task<User> AddMemberAsync(AssetRouteFixture f, WallRole role)
    {
        var user = new User { Identifier = $"{role}@test", DisplayName = role.ToString() };
        await ChangeAsync(f, db =>
        {
            db.Users.Add(user);
            db.WallMembers.Add(new WallMember { WallId = f.Harness.WallId, UserId = user.Id, Role = role });
            return Task.CompletedTask;
        });
        return user;
    }

    private static async Task<WallScanFile> FileAsync(
        AssetRouteFixture f, WallScanFileKind kind, byte[] bytes, string type, Guid? zoomId, Guid? meshId, int level = 0, int col = 0, string? box = null) => new()
    {
        Kind = kind, ZoomId = zoomId, MeshId = meshId, Level = level, Col = col, BoxJson = box, ContentType = type,
        StoredPath = await f.CaptureFiles.SaveAsync(bytes, ".bin", default), SizeBytes = bytes.Length, Sha256 = ContentHash.Of(bytes),
    };
}
