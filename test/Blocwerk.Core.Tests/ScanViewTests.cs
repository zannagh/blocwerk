// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Assets;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services.ScanView;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests;

/// <summary>The scan imagery behind the photo viewer: what is listed, what still counts, and who may see it.</summary>
public sealed class ScanViewTests : IDisposable
{
    private static readonly byte[] TileBytes = [31, 31, 31];
    private static readonly byte[] ChunkBytes = [32, 32];
    private static readonly byte[] TextureBytes = [33];

    private const string GoodFace = """[{"id":"0","errorPx":1.4,"outline":[[0,0],[2600,0],[2600,1300]]}]""";

    private readonly AssetRouteFixture f = new();

    public void Dispose() => f.Dispose();

    [Fact]
    public async Task AMember_GetsTheTiles_TheCameraAndTheMesh()
    {
        await SeedAsync();

        var document = await Service().GetAsync(f.Harness.WallId);

        var panel = Assert.Single(document!.Panels);
        Assert.Equal(AssetRouteFixture.Hex(TileBytes), panel.Levels["2"]["1_0"]);
        Assert.Equal(1594.5, panel.Camera!.F);
        Assert.Equal(AssetRouteFixture.Hex(TextureBytes), document.Mesh!.Texture);
        var chunk = Assert.Single(document.Mesh.Chunks);
        Assert.Equal(new double[] { 0, 0, -50 }, chunk.Min);
        Assert.Equal(new double[] { 500, 500, 120 }, chunk.Max);
        foreach (var bytes in new[] { TileBytes, ChunkBytes, TextureBytes })
        {
            Assert.Equal(bytes, AssetRouteFixture.Body(await GetFileAsync(bytes)));
        }
    }

    [Fact]
    public async Task AWallWithoutScanImagery_HasNone()
    {
        await f.SeedAsync();

        Assert.Null(await Service().GetAsync(f.Harness.WallId));
    }

    [Fact]
    public async Task AReplacedPhoto_DropsItsTiles_AndTheirFiles()
    {
        await SeedAsync();
        await ChangeAsync(async db => (await db.WallPanels.SingleAsync(p => p.Id == f.Seeded.PanelId)).Photo = [99, 99]);

        Assert.Null(await Service().GetAsync(f.Harness.WallId));
        Assert.Equal(StatusCodes.Status404NotFound, (await GetFileAsync(TileBytes)).Response.StatusCode);
    }

    [Fact]
    public async Task AnInactiveModel_KeepsTheTiles_ButNoMeshAndNoCamera()
    {
        await SeedAsync();
        await ChangeAsync(async db => (await db.WallGeometryModels.SingleAsync(m => m.WallId == f.Harness.WallId && m.IsActive)).IsActive = false);

        var document = await Service().GetAsync(f.Harness.WallId);

        Assert.Null(document!.Mesh);
        Assert.Null(Assert.Single(document.Panels).Camera);
        Assert.Equal(StatusCodes.Status404NotFound, (await GetFileAsync(ChunkBytes)).Response.StatusCode);
    }

    [Fact]
    public async Task AGuest_GetsNothing()
    {
        await SeedAsync();
        f.Caller = await AddMemberAsync(WallRole.Guest);

        await AssertRefusedAsync();
    }

    [Fact]
    public async Task APlainMember_GetsIt()
    {
        await SeedAsync();
        f.Caller = await AddMemberAsync(WallRole.Member);

        Assert.NotNull(await Service().GetAsync(f.Harness.WallId));
        Assert.Equal(StatusCodes.Status200OK, (await GetFileAsync(TileBytes)).Response.StatusCode);
    }

    [Fact]
    public async Task AKioskTablet_ActingAsTheOwner_GetsNothing()
    {
        await SeedAsync();
        f.BindKiosk(f.Harness.WallId);

        await AssertRefusedAsync();
    }

    [Fact]
    public async Task AShareLink_GetsNothing()
    {
        await SeedAsync();
        f.Caller = null;

        await AssertRefusedAsync(AssetRouteFixture.ShareToken);
    }

    [Fact]
    public async Task AFileOfAnotherWall_IsNotServed()
    {
        await SeedAsync();

        var http = await f.GetAsync(f.Seeded.OtherWallId, AssetRouteFixture.Hex(TileBytes));

        Assert.Equal(StatusCodes.Status404NotFound, http.Response.StatusCode);
    }

    [Theory]
    [InlineData("5", true)]
    [InlineData("5.1", false)]
    [InlineData("null", false)]
    public async Task AFaceOverFivePixels_OrUnmeasured_StaysPhoto(string errorPx, bool lens)
    {
        await SeedAsync();
        await SetCameraAsync(CameraWith($$"""[{"id":"0","errorPx":1,"outline":[[0,0],[9,0],[9,9]]},{"id":"1","errorPx":{{errorPx}},"outline":[[0,0],[9,0],[9,9]]}]"""));

        var faces = Assert.Single((await Service().GetAsync(f.Harness.WallId))!.Panels).Camera!.Faces!;

        Assert.True(faces[0].Lens);
        Assert.Equal(lens, faces[1].Lens);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("""[{"id":"0","errorPx":5.8,"outline":[[0,0],[9,0],[9,9]]}]""")]
    [InlineData("""[{"id":"0","errorPx":1,"outline":[[0,0],[9,0],[9,9]]},{"id":"1","errorPx":9,"outline":[[0,0],[9]]}]""")]
    public async Task WithoutAUsableFaceThatFits_ThereIsNoCamera_ButTheTilesStay(string faces)
    {
        await SeedAsync();
        await SetCameraAsync(CameraWith(faces));

        var panel = Assert.Single((await Service().GetAsync(f.Harness.WallId))!.Panels);

        Assert.Null(panel.Camera);
        Assert.NotEmpty(panel.Levels);
    }

    private static string CameraWith(string faces) =>
        $$"""{"f":1594.5,"cx":1300,"cy":650,"k1":0,"k2":0,"r":[1,0,0,0,1,0,0,0,1],"t":[0,0,3000],"faces":{{faces}}}""";

    private Task SetCameraAsync(string json) =>
        ChangeAsync(async db => (await db.WallScanZooms.SingleAsync()).CameraJson = json);

    private ScanViewService Service() => new(f.Harness.DbContextFactory, f.CurrentUser, f.Kiosk);

    private Task<DefaultHttpContext> GetFileAsync(byte[] bytes, string? token = null) =>
        f.GetAsync(f.Harness.WallId, AssetRouteFixture.Hex(bytes), token: token);

    private async Task AssertRefusedAsync(string? token = null)
    {
        Assert.Null(await Service().GetAsync(f.Harness.WallId));
        foreach (var bytes in new[] { TileBytes, ChunkBytes, TextureBytes })
        {
            Assert.Equal(StatusCodes.Status404NotFound, (await GetFileAsync(bytes, token)).Response.StatusCode);
        }
    }

    private async Task<User> AddMemberAsync(WallRole role)
    {
        var user = new User { Identifier = $"{role}@test", DisplayName = role.ToString() };
        await ChangeAsync(db =>
        {
            db.Users.Add(user);
            db.WallMembers.Add(new WallMember { WallId = f.Harness.WallId, UserId = user.Id, Role = role });
            return Task.CompletedTask;
        });
        return user;
    }

    private async Task ChangeAsync(Func<Data.BlocwerkDbContext, Task> change)
    {
        await using var db = f.Harness.CreateContext();
        await change(db);
        await db.SaveChangesAsync();
    }

    private async Task SeedAsync()
    {
        await f.SeedAsync();
        await ChangeAsync(async db =>
        {
            var model = await db.WallGeometryModels.SingleAsync(m => m.WallId == f.Harness.WallId);
            model.IsActive = true;
            var zoom = new WallScanZoom
            {
                PanelId = f.Seeded.PanelId, PhotoSha256 = ContentHash.Of(f.PanelBytes), GeometryModelId = model.Id,
                Width = 2600, Height = 1300, TileSize = 1536, FadeFrom = 1.5, FadeTo = 3,
                CameraJson = CameraWith(GoodFace),
            };
            var mesh = new WallScanMesh { GeometryModelId = model.Id, TextureWidth = 8, TextureHeight = 8 };
            db.AddRange(zoom, mesh);
            db.WallScanFiles.Add(await FileAsync(WallScanFileKind.Tile, TileBytes, "image/webp", zoom.Id, null, level: 2, col: 1));
            db.WallScanFiles.Add(await FileAsync(WallScanFileKind.MeshChunk, ChunkBytes, "application/octet-stream", null, mesh.Id, box: "[0,0,-50,500,500,120]"));
            db.WallScanFiles.Add(await FileAsync(WallScanFileKind.MeshTexture, TextureBytes, "image/jpeg", null, mesh.Id));
        });
    }

    private async Task<WallScanFile> FileAsync(
        WallScanFileKind kind, byte[] bytes, string type, Guid? zoomId, Guid? meshId, int level = 0, int col = 0, string? box = null) => new()
    {
        Kind = kind, ZoomId = zoomId, MeshId = meshId, Level = level, Col = col, BoxJson = box, ContentType = type,
        StoredPath = await f.CaptureFiles.SaveAsync(bytes, ".bin", default), SizeBytes = bytes.Length, Sha256 = ContentHash.Of(bytes),
    };
}
