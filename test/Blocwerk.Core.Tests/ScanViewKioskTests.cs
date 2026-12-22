// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.ScanView;
using Blocwerk.Web.Endpoints;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>The scan view on a kiosk tablet: only on its own wall, and only where a wall admin turned it on.</summary>
public sealed class ScanViewKioskTests : IDisposable
{
    private readonly AssetRouteFixture f = new();

    public void Dispose() => f.Dispose();

    [Fact]
    public async Task AKioskWithNobodyPicked_GetsNothing_WhileTheSettingIsOff()
    {
        await ScanViewSeed.SeedAsync(f);
        PickNobody();

        await AssertRefusedAsync();
    }

    [Fact]
    public async Task AKioskWithNobodyPicked_GetsTheScanView_WhenTheSettingIsOn()
    {
        await ScanViewSeed.SeedAsync(f);
        await ShowOnKioskAsync(true);
        PickNobody();

        await AssertAllowedAsync();
    }

    [Fact]
    public async Task OnAKiosk_TheScanFiles_AreNeverStored()
    {
        await ScanViewSeed.SeedAsync(f);
        await ShowOnKioskAsync(true);
        PickNobody();

        foreach (var bytes in new[] { ScanViewSeed.TileBytes, ScanViewSeed.ChunkBytes, ScanViewSeed.TextureBytes })
        {
            var http = await GetFileAsync(bytes);
            Assert.Equal(StatusCodes.Status200OK, http.Response.StatusCode);
            Assert.Equal(AssetResponse.NoStoreCacheControl, http.Response.Headers.CacheControl.ToString());
        }
    }

    [Fact]
    public async Task OffTheTablet_AMember_GetsTheScanFiles_Cacheable()
    {
        await ScanViewSeed.SeedAsync(f);

        var http = await GetFileAsync(ScanViewSeed.TileBytes);

        Assert.NotEqual(AssetResponse.NoStoreCacheControl, http.Response.Headers.CacheControl.ToString());
    }

    [Fact]
    public async Task AKioskActingAsAMember_GetsTheScanView_WhenTheSettingIsOn()
    {
        await ScanViewSeed.SeedAsync(f);
        await ShowOnKioskAsync(true);
        f.Caller = await ScanViewSeed.AddMemberAsync(f, WallRole.Member);
        f.BindKiosk(f.Harness.WallId);

        await AssertAllowedAsync();
    }

    /// <summary>The close-ups were cut from the photo before its crop; the tablet gets those of the photo it shows, no others.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ACroppedPhoto_ShowsTheTabletWholeTilesInsideTheCropOnly(bool picked)
    {
        await ScanViewSeed.SeedAsync(f);
        await ShowOnKioskAsync(true);
        byte[] crosses = [44, 44], outside = [45, 45];
        await ScanViewSeed.CropAsync(f, crosses, outside);
        PickNobody();
        if (picked)
        {
            f.Caller = await ScanViewSeed.AddMemberAsync(f, WallRole.Member);
        }

        var document = Assert.IsType<ScanViewDocument>(await Service().GetAsync(f.Harness.WallId));

        Assert.Equal(AssetRouteFixture.Hex(ScanViewSeed.TileBytes), Assert.Single(Assert.Single(document.Panels).Levels["2"]).Value);
        Assert.Equal(StatusCodes.Status200OK, (await GetFileAsync(ScanViewSeed.TileBytes)).Response.StatusCode);
        Assert.Equal(StatusCodes.Status200OK, (await GetFileAsync(ScanViewSeed.ChunkBytes)).Response.StatusCode);
        Assert.Equal(StatusCodes.Status404NotFound, (await GetFileAsync(crosses)).Response.StatusCode);
        Assert.Equal(StatusCodes.Status404NotFound, (await GetFileAsync(outside)).Response.StatusCode);
    }

    [Fact]
    public async Task AGuestPickedAtTheKiosk_StillGetsNothing()
    {
        await ScanViewSeed.SeedAsync(f);
        await ShowOnKioskAsync(true);
        f.Caller = await ScanViewSeed.AddMemberAsync(f, WallRole.Guest);
        f.BindKiosk(f.Harness.WallId);

        await AssertRefusedAsync();
    }

    [Fact]
    public async Task TheKioskOfAnotherWall_StillGetsNothing()
    {
        await ScanViewSeed.SeedAsync(f);
        await ShowOnKioskAsync(true);
        f.Caller = null;
        f.BindKiosk(f.Seeded.OtherWallId);

        await AssertRefusedAsync();
    }

    [Fact]
    public async Task AKioskWithARevokedKey_GetsNothing()
    {
        await ScanViewSeed.SeedAsync(f);
        await ShowOnKioskAsync(true);
        PickNobody();
        f.KioskKeys.IsKeyValidAsync(Arg.Any<Guid>(), Arg.Any<Guid>(), Arg.Any<CancellationToken>()).Returns(false);

        await AssertRefusedAsync();
    }

    [Fact]
    public async Task AShareLink_StillGetsNothing_WhenTheSettingIsOn()
    {
        await ScanViewSeed.SeedAsync(f);
        await ShowOnKioskAsync(true);
        f.Caller = null;

        await AssertRefusedAsync(AssetRouteFixture.ShareToken);
    }

    [Fact]
    public async Task AWallAdmin_TurnsItOn_ButTheTabletCannot()
    {
        await ScanViewSeed.SeedAsync(f);

        await Walls(kiosk: null).SetKioskScanViewAsync(f.Harness.WallId, true);
        Assert.True(await ShownOnKioskAsync());

        f.BindKiosk(f.Harness.WallId);
        await Assert.ThrowsAsync<KioskRestrictedException>(() => Walls(f.Kiosk).SetKioskScanViewAsync(f.Harness.WallId, false));
        Assert.True(await ShownOnKioskAsync());
    }

    [Fact]
    public async Task APlainMember_CannotTurnItOn()
    {
        await ScanViewSeed.SeedAsync(f);
        f.Harness.ActingUser = await ScanViewSeed.AddMemberAsync(f, WallRole.Member);

        await Assert.ThrowsAnyAsync<Exception>(() => Walls(kiosk: null).SetKioskScanViewAsync(f.Harness.WallId, true));
        Assert.False(await ShownOnKioskAsync());
    }

    private void PickNobody()
    {
        f.Caller = null;
        f.BindKiosk(f.Harness.WallId);
    }

    private WallService Walls(IKioskContext? kiosk) => new(
        f.Harness.DbContextFactory, f.Harness.CurrentUser, f.Harness.HoldDetection, f.Harness.ActivityLog, NullLogger<WallService>.Instance, kiosk);

    private ScanViewService Service() => new(f.Harness.DbContextFactory, f.CurrentUser, f.Kiosk, f.KioskKeys);

    private Task ShowOnKioskAsync(bool shown) => ScanViewSeed.ChangeAsync(f, async db =>
        (await db.Walls.IgnoreQueryFilters().SingleAsync(w => w.Id == f.Harness.WallId)).ShowScanViewOnKiosk = shown);

    private async Task<bool> ShownOnKioskAsync()
    {
        await using var db = f.Harness.CreateContext();
        return await db.Walls.IgnoreQueryFilters().Where(w => w.Id == f.Harness.WallId).Select(w => w.ShowScanViewOnKiosk).SingleAsync();
    }

    private Task<DefaultHttpContext> GetFileAsync(byte[] bytes, string? token = null) =>
        f.GetAsync(f.Harness.WallId, AssetRouteFixture.Hex(bytes), token: token);

    private async Task AssertAllowedAsync()
    {
        var document = await Service().GetAsync(f.Harness.WallId);
        Assert.NotNull(document?.Mesh);
        Assert.NotNull(Assert.Single(document!.Panels).Camera);
        foreach (var bytes in new[] { ScanViewSeed.TileBytes, ScanViewSeed.ChunkBytes, ScanViewSeed.TextureBytes })
        {
            Assert.Equal(StatusCodes.Status200OK, (await GetFileAsync(bytes)).Response.StatusCode);
        }
    }

    private async Task AssertRefusedAsync(string? token = null)
    {
        Assert.Null(await Service().GetAsync(f.Harness.WallId));
        foreach (var bytes in new[] { ScanViewSeed.TileBytes, ScanViewSeed.ChunkBytes, ScanViewSeed.TextureBytes })
        {
            Assert.Equal(StatusCodes.Status404NotFound, (await GetFileAsync(bytes, token)).Response.StatusCode);
        }
    }
}
