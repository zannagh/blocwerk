// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Services.ScanView;
using Blocwerk.Web.Endpoints;
using Microsoft.AspNetCore.Http;
using NSubstitute;

namespace Blocwerk.Core.Tests.View3DSessions;

/// <summary>
/// The 3D view the companion app opens (a visit of <see cref="WallVisitScope.View3D"/> scope, nobody signed in) gets
/// the scan mesh its member gets on the web: the mesh document and the mesh files. A session opened for a guest, a plain
/// visitor link and a session of another wall still get nothing, as on the web. A visitor's browser keeps no copy of
/// the 3D document: it is served <c>no-store</c>.
/// </summary>
public sealed class View3DSessionScanMeshTests : IDisposable
{
    private readonly View3DDocumentFixture f = new();

    private AssetRouteFixture Assets => f.Assets;

    public void Dispose() => f.Dispose();

    [Fact]
    public async Task TheSessionOpenedForAMember_GetsTheMeshFiles()
    {
        await ScanViewSeed.SeedAsync(Assets);
        OpenSession(WallVisitScope.View3D, Assets.Harness.Owner.Id, f.WallId);

        foreach (var bytes in new[] { ScanViewSeed.ChunkBytes, ScanViewSeed.TextureBytes })
        {
            Assert.Equal(StatusCodes.Status200OK, (await GetFileAsync(bytes)).Response.StatusCode);
        }
    }

    [Fact]
    public async Task TheSessionOpenedForAMember_GetsTheMeshDocument()
    {
        await Assets.SeedAsync();
        var mesh = new ScanViewMesh(new string('a', 64), 8, 8, [new ScanViewChunk(new string('b', 64), 2, [0, 0, 0], [1, 1, 1])]);
        var sha = f.Store.Publish(View3DDocumentFixture.ViewOf(f.WallId) with { ScanMesh = mesh }).Sha;
        OpenSession(WallVisitScope.View3D, Assets.Harness.Owner.Id, f.WallId);

        var http = await f.GetAsync(f.WallId, sha);

        Assert.Equal(StatusCodes.Status200OK, http.Response.StatusCode);
        Assert.Equal(AssetResponse.NoStoreCacheControl, http.Response.Headers.CacheControl.ToString());
    }

    [Theory]
    [InlineData(WallVisitScope.View3D)]
    [InlineData(WallVisitScope.Wall)]
    public async Task AVisitorsDocument_IsNeverStored_AMembersIs(WallVisitScope scope)
    {
        var sha = await f.SeedAsync();

        var member = await f.GetAsync(f.WallId, sha);
        OpenSession(scope, Assets.Harness.Owner.Id, f.WallId);
        var visitor = await f.GetAsync(f.WallId, sha);

        Assert.Equal(AssetResponse.RevalidateCacheControl, member.Response.Headers.CacheControl.ToString());
        Assert.Equal(StatusCodes.Status200OK, visitor.Response.StatusCode);
        Assert.Equal(AssetResponse.NoStoreCacheControl, visitor.Response.Headers.CacheControl.ToString());
    }

    [Fact]
    public async Task TheSessionOpenedForAGuest_GetsNoMeshFiles()
    {
        await ScanViewSeed.SeedAsync(Assets);
        var guest = await ScanViewSeed.AddMemberAsync(Assets, WallRole.Guest);
        OpenSession(WallVisitScope.View3D, guest.Id, f.WallId);

        await AssertRefusedAsync();
    }

    [Fact]
    public async Task APlainVisitorLink_GetsNoMeshFiles()
    {
        await ScanViewSeed.SeedAsync(Assets);
        OpenSession(WallVisitScope.Wall, Assets.Harness.Owner.Id, f.WallId);

        await AssertRefusedAsync();
    }

    [Fact]
    public async Task ASessionOfAnotherWall_GetsNoMeshFiles()
    {
        await ScanViewSeed.SeedAsync(Assets);
        OpenSession(WallVisitScope.View3D, Assets.Harness.Owner.Id, Assets.Seeded.OtherWallId);

        await AssertRefusedAsync();
    }

    /// <summary>Nobody signed in; the session context holds a live visit as KioskContext resolves one.</summary>
    private void OpenSession(WallVisitScope scope, Guid creatorId, Guid wallId)
    {
        Assets.Caller = null;
        Assets.Kiosk.IsKiosk.Returns(false);
        Assets.Kiosk.VisitorWallId.Returns(wallId);
        Assets.Kiosk.VisitorScope.Returns(scope);
        Assets.Kiosk.VisitorCreatorId.Returns(creatorId);
    }

    private Task<DefaultHttpContext> GetFileAsync(byte[] bytes) =>
        Assets.GetAsync(f.WallId, AssetRouteFixture.Hex(bytes));

    private async Task AssertRefusedAsync()
    {
        foreach (var bytes in new[] { ScanViewSeed.ChunkBytes, ScanViewSeed.TextureBytes })
        {
            Assert.Equal(StatusCodes.Status404NotFound, (await GetFileAsync(bytes)).Response.StatusCode);
        }
    }
}
