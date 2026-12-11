// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Assets;
using Blocwerk.Core.Assets;
using Blocwerk.Core.Enums;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests;

/// <summary>
/// The scan mesh in the manifest, which is what "Save 3D offline" downloads: a member gets its pieces and its texture,
/// and nobody who may not see scan imagery is told about them.
/// </summary>
public class ManifestScanMeshTests
{
    private static readonly string Chunk = Hex(ScanViewSeed.ChunkBytes);
    private static readonly string Texture = Hex(ScanViewSeed.TextureBytes);

    [Theory]
    [InlineData(WallRole.Member)]
    [InlineData(WallRole.Moderator)]
    [InlineData(WallRole.Admin)]
    public async Task AMember_GetsThePiecesAndTheTexture_In3D_AndCanFetchThem(WallRole role)
    {
        using var f = await SeedAsync();
        f.Assets.Caller = await ScanViewSeed.AddMemberAsync(f.Assets, role);

        var manifest = (await f.GetAsync())!;

        var mesh = manifest.Assets.Where(IsMesh).ToList();
        Assert.Equal(
            [(ManifestAssetKinds.MeshChunk, Chunk, 2L), (ManifestAssetKinds.MeshTexture, Texture, 1L)],
            mesh.Select(a => (a.Kind, a.Sha!, a.Bytes)));
        Assert.All(mesh, a => Assert.Equal(ManifestTiers.View3d, a.Tier));
        Assert.DoesNotContain(manifest.Assets, a => a.Sha == Hex(ScanViewSeed.TileBytes));
        foreach (var asset in mesh)
        {
            var response = await f.Assets.GetAsync(f.WallId, asset.Sha!, method: HttpMethods.Head);
            Assert.Equal(StatusCodes.Status200OK, response.Response.StatusCode);
        }
    }

    [Fact]
    public async Task AGuest_GetsAMembersListWithoutTheMesh_EvenFromAWarmCache()
    {
        using var f = await SeedAsync();
        var member = (await f.GetAsync())!;
        f.Assets.Caller = await ScanViewSeed.AddMemberAsync(f.Assets, WallRole.Guest);

        var guest = (await f.GetAsync())!;

        Assert.DoesNotContain(guest.Assets, IsMesh);
        Assert.Equal(member.Assets.Where(a => !IsMesh(a)).Select(a => a.Sha), guest.Assets.Select(a => a.Sha));
        Assert.NotEqual(member.Sha, guest.Sha);
        Assert.Equal(member.Totals.View3d - 3, guest.Totals.View3d);
        Assert.NotNull(guest.Cursor);
    }

    [Fact]
    public async Task AShareLink_GetsNoMesh()
    {
        using var f = await SeedAsync();
        f.Assets.Caller = null;

        Assert.DoesNotContain((await f.GetAsync(AssetRouteFixture.ShareToken))!.Assets, IsMesh);
    }

    [Fact]
    public async Task AKiosk_GetsNoMesh_EvenWithItsScanViewOn()
    {
        using var f = await SeedAsync();
        await ScanViewSeed.ChangeAsync(f.Assets, db => db.Walls.Where(w => w.Id == f.WallId)
            .ExecuteUpdateAsync(s => s.SetProperty(w => w.ShowScanViewOnKiosk, true)));
        f.BindKiosk();

        Assert.DoesNotContain((await f.GetAsync())!.Assets, IsMesh);
    }

    private static async Task<ManifestFixture> SeedAsync()
    {
        var f = new ManifestFixture();
        await ScanViewSeed.SeedAsync(f.Assets);
        return f;
    }

    private static bool IsMesh(ManifestAsset asset) =>
        asset.Kind is ManifestAssetKinds.MeshChunk or ManifestAssetKinds.MeshTexture;

    private static string Hex(byte[] bytes) => ContentHash.ToHex(ContentHash.Of(bytes))!;
}
