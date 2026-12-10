// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Assets;
using Blocwerk.Core.Assets.Documents;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Geometry.View3D;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>
/// Which photo-real geometry the 3D view gets: the wall's live scan mesh, with the splat as its fallback, for the viewers
/// the photo magnifier shows scan imagery to (members); only the splat, as before, for a share link, a guest and a kiosk
/// tablet, and on a wall without a live scan mesh. The 3D view the app opens for a member gets what that member gets.
/// </summary>
public sealed class Wall3DScanMeshTests : IDisposable
{
    private static readonly byte[] ChunkBytes = [32, 32];
    private static readonly byte[] TextureBytes = [33];

    private readonly WallTestHarness h = new();
    private readonly CaptureScenario s;

    public Wall3DScanMeshTests() => s = new CaptureScenario(h);

    public void Dispose()
    {
        s.Dispose();
        h.Dispose();
    }

    [Fact]
    public async Task AMember_GetsTheScanMesh_AndTheSplatAsItsFallback()
    {
        await SeedAsync(withMesh: true);

        var view = await ViewAsync();

        var mesh = view.ScanMesh!;
        Assert.Equal(Hex(TextureBytes), mesh.Texture);
        Assert.Equal((4040, 3644), (mesh.TextureWidth, mesh.TextureHeight));
        var chunk = Assert.Single(mesh.Chunks);
        Assert.Equal(Hex(ChunkBytes), chunk.Sha);
        Assert.Equal("0,-2000,-100", string.Join(',', chunk.Min));
        Assert.Equal("600,0,2300", string.Join(',', chunk.Max));
        Assert.NotNull(view.SplatUrl);
        Assert.NotEmpty(view.SplatLevels);
        Assert.NotNull(view.SplatMatrix);
        Assert.NotEmpty(view.Textures);
    }

    [Fact]
    public async Task AWallWithoutAScanMesh_KeepsTheSplat()
    {
        await SeedAsync(withMesh: false);

        var view = await ViewAsync();

        Assert.Null(view.ScanMesh);
        Assert.NotNull(view.SplatUrl);
        Assert.NotNull(view.SplatMatrix);
    }

    [Fact]
    public async Task AMeshOfAnInactiveModel_IsNotShown()
    {
        await SeedAsync(withMesh: true);
        await ChangeAsync(async db =>
        {
            var other = new WallGeometryModel { WallId = h.WallId, Json = "{}", Source = "test", IsActive = false };
            db.WallGeometryModels.Add(other);
            (await db.WallScanMeshes.SingleAsync()).GeometryModelId = other.Id;
        });

        var view = await ViewAsync();

        Assert.Null(view.ScanMesh);
        Assert.NotNull(view.SplatUrl);
    }

    [Fact]
    public async Task AShareLink_KeepsTheSplat()
    {
        await SeedAsync(withMesh: true);
        await ChangeAsync(async db => (await db.Walls.SingleAsync(w => w.Id == h.WallId)).ShareToken = "tok");
        h.CurrentUser.GetCurrentUserAsync().Returns(_ => Task.FromException<User>(new UnauthorizedAccessException()));

        var view = await ViewAsync(shareToken: "tok");

        Assert.Null(view.ScanMesh);
        Assert.Contains("token=tok", view.SplatUrl);
    }

    [Fact]
    public async Task AGuest_KeepsTheSplat()
    {
        await SeedAsync(withMesh: true);
        var guest = new User { Identifier = "guest@test", DisplayName = "Guest" };
        await ChangeAsync(db =>
        {
            db.Users.Add(guest);
            db.WallMembers.Add(new WallMember { WallId = h.WallId, UserId = guest.Id, Role = WallRole.Guest });
            return Task.CompletedTask;
        });
        h.CurrentUser.GetCurrentUserAsync().Returns(guest);

        var view = await ViewAsync();

        Assert.Null(view.ScanMesh);
        Assert.NotNull(view.SplatUrl);
    }

    [Fact]
    public async Task AKioskTablet_ActingAsTheOwner_KeepsTheSplat()
    {
        await SeedAsync(withMesh: true);

        // The wall's kiosk scan view covers the photo viewer only: the tablet keeps its 3D on the device.
        await using (var db = h.CreateContext())
        {
            (await db.Walls.IgnoreQueryFilters().SingleAsync(w => w.Id == h.WallId)).ShowScanViewOnKiosk = true;
            await db.SaveChangesAsync();
        }

        var kiosk = Substitute.For<IKioskContext>();
        kiosk.IsKiosk.Returns(true);
        kiosk.KioskWallId.Returns(h.WallId);

        var view = await ViewAsync(kiosk: kiosk);

        Assert.Null(view.ScanMesh);
        Assert.NotNull(view.SplatUrl);
    }

    [Theory]
    [InlineData(WallVisitScope.View3D, true)]
    [InlineData(WallVisitScope.Wall, false)]
    public async Task TheAppsSession_OpenedForTheOwner_GetsTheScanMesh(WallVisitScope scope, bool getsMesh)
    {
        await SeedAsync(withMesh: true);
        VisitFixture.GoAnonymous(h);
        var visit = VisitFixture.Visitor(h.WallId);
        visit.VisitorScope.Returns(scope);
        visit.VisitorCreatorId.Returns(h.Owner.Id);
        var stamped = VisitFixture.Stamped(h, visit);
        var walls = new WallService(stamped, h.CurrentUser, h.HoldDetection, h.ActivityLog, NullLogger<WallService>.Instance, visit);
        var service = new Wall3DViewService(
            walls, h.CurrentUser, stamped, Wall3DViewAccessTests.Captures(h, visit), NullLogger<Wall3DViewService>.Instance,
            kioskContext: visit);

        var view = (await service.BuildAsync(h.WallId, null)).View!;

        Assert.Equal(getsMesh, view.ScanMesh is not null);
        Assert.NotNull(view.SplatUrl);
    }

    [Fact]
    public async Task TheMeshView_IsItsOwnDocument_BesideTheSplatOne()
    {
        await SeedAsync(withMesh: true);
        var store = new View3DDocumentStore();

        var member = store.Publish(await ViewAsync());
        await ChangeAsync(async db => (await db.Walls.SingleAsync(w => w.Id == h.WallId)).ShareToken = "tok");
        var shared = store.Publish(await ViewAsync(shareToken: "tok"));

        Assert.NotEqual(member.Sha, shared.Sha);
        Assert.Contains("\"scanMesh\":{", System.Text.Encoding.UTF8.GetString(store.Find(h.WallId, member.Sha)!.Json));
        Assert.Contains("\"scanMesh\":null", System.Text.Encoding.UTF8.GetString(store.Find(h.WallId, shared.Sha)!.Json));
    }

    private static string Hex(byte[] bytes) => ContentHash.ToHex(ContentHash.Of(bytes))!;

    private async Task<Wall3DView> ViewAsync(string? shareToken = null, IKioskContext? kiosk = null)
    {
        var service = new Wall3DViewService(
            h.WallService, h.CurrentUser, h.DbContextFactory, Wall3DViewAccessTests.Captures(h), NullLogger<Wall3DViewService>.Instance,
            kioskContext: kiosk);
        var result = await service.BuildAsync(h.WallId, null, shareToken);
        Assert.Equal(Wall3DViewStatus.Ok, result.Status);
        return result.View!;
    }

    private async Task SeedAsync(bool withMesh)
    {
        s.SplatClient.IsConfigured = true;
        await s.Processor.ProcessAsync(await s.StartCaptureAsync(), CancellationToken.None);
        if (!withMesh)
        {
            return;
        }

        await ChangeAsync(async db =>
        {
            var model = await db.WallGeometryModels.SingleAsync(m => m.WallId == h.WallId && m.IsActive);
            var mesh = new WallScanMesh { GeometryModelId = model.Id, TextureWidth = 4040, TextureHeight = 3644 };
            db.WallScanMeshes.Add(mesh);
            db.WallScanFiles.Add(File(WallScanFileKind.MeshChunk, ChunkBytes, mesh.Id, "[0,-2000,-100,600,0,2300]"));
            db.WallScanFiles.Add(File(WallScanFileKind.MeshTexture, TextureBytes, mesh.Id, null));
        });
    }

    private static WallScanFile File(WallScanFileKind kind, byte[] bytes, Guid meshId, string? box) => new()
    {
        Kind = kind, MeshId = meshId, BoxJson = box, ContentType = "application/octet-stream",
        StoredPath = $"scan/{Hex(bytes)}.bin", SizeBytes = bytes.Length, Sha256 = ContentHash.Of(bytes),
    };

    private async Task ChangeAsync(Func<Data.BlocwerkDbContext, Task> change)
    {
        await using var db = h.CreateContext();
        await change(db);
        await db.SaveChangesAsync();
    }
}
