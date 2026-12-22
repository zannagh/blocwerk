// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using Blocwerk.Core.Access;
using Blocwerk.Core.Assets;
using Blocwerk.Core.Assets.Resolution;
using Blocwerk.Core.Capture;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services.ScanView;
using Blocwerk.Core.Tests.Public;
using Blocwerk.Web.Endpoints;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using static Blocwerk.Core.Tests.ScanViewSeed;

namespace Blocwerk.Core.Tests;

public sealed class PublicScanGrantTests : IDisposable
{
    private readonly AssetRouteFixture f = new();

    private Guid WallId => f.Harness.WallId;

    private PublicOnlyDbContextFactory Reads => new(f.Harness.RootContextFactory, f.PublicWalls);

    public void Dispose() => f.Dispose();

    [Fact]
    public async Task Crop_ListsAndServesOnlyWholeTilesToThePublic()
    {
        await OpenAsync();
        byte[] crosses = [44, 44], outside = [45, 45];
        await ChangeAsync(f, async db =>
        {
            var panel = await db.WallPanels.SingleAsync(p => p.Id == f.Seeded.PanelId);
            db.WallPanelCrops.Add(new WallPanelCrop
            {
                WallPanelId = panel.Id, OriginalPhoto = panel.Photo!, OriginalPhotoContentType = panel.PhotoContentType,
                Left = 0.25, Top = 0, Width = 0.55, Height = 1,
            });
            panel.Photo = [12, 45];
            var zoomId = await db.WallScanZooms.Select(z => z.Id).SingleAsync();
            db.WallScanFiles.Add(await TileAsync(zoomId, crosses, col: 0));
            db.WallScanFiles.Add(await TileAsync(zoomId, outside, col: 3));
        });

        var scans = new ScanViewService(f.Harness.DbContextFactory, f.CurrentUser, f.Kiosk, f.KioskKeys, Reads);
        var document = Assert.IsType<ScanViewDocument>(await scans.GetPublicAsync(WallId));
        Assert.Equal(AssetRouteFixture.Hex(TileBytes), Assert.Single(Assert.Single(document.Panels).Levels["2"]).Value);
        Assert.Equal(200, (await GetAsync(TileBytes)).Response.StatusCode);
        foreach (var bytes in new[] { crosses, outside })
        {
            Assert.Equal(404, (await GetAsync(bytes)).Response.StatusCode);
            Assert.Equal(404, (await GetAsync(bytes, "HEAD")).Response.StatusCode);
            Assert.Equal(404, (await GetAsync(bytes, configure: h => h.Request.Headers.IfNoneMatch = "*")).Response.StatusCode);
        }

        f.Caller = f.Harness.Owner;
        var member = Assert.IsType<ScanViewDocument>(await scans.GetAsync(WallId));
        Assert.Equal(3, Assert.Single(member.Panels).Levels["2"].Count);
        foreach (var bytes in new[] { TileBytes, crosses, outside })
        {
            Assert.Equal(200, (await GetAsync(bytes)).Response.StatusCode);
        }
    }

    [Fact]
    public async Task SwitchOff_ChallengesBothTokenlessRoutesBeforeTheHandler()
    {
        await OpenAsync();
        f.PublicWalls = PublicWallsSwitch.Off;
        await using var server = await PublicReadPipeline.StartAsync(f.PublicWalls, services =>
        {
            f.AddServices(services);
            services.AddSingleton(Reads).AddSingleton<IScanViewService, ScanViewService>();
        }, app =>
        {
            app.MapScanView();
            app.MapAssets();
        });

        using var lens = await server.Client.GetAsync($"/api/walls/{WallId}/scan-view");
        using var tile = await server.Client.GetAsync($"/api/walls/{WallId}/a/{AssetRouteFixture.Hex(TileBytes)}");
        Assert.Equal(HttpStatusCode.Unauthorized, tile.StatusCode);
        Assert.Equal(tile.StatusCode, lens.StatusCode);
    }

    [Fact]
    public async Task SharedHashWithRange_StillRequiresTheRequestedWallsGrant()
    {
        await OpenAsync();
        var otherId = f.Seeded.OtherWallId;
        await ChangeAsync(f, async db =>
        {
            var panel = await db.WallPanels.SingleAsync(p => p.WallId == otherId);
            var zoom = new WallScanZoom { PanelId = panel.Id, PhotoSha256 = panel.PhotoSha256!, Width = 1, Height = 1, TileSize = 1 };
            db.WallScanZooms.Add(zoom);
            db.WallScanFiles.Add(await TileAsync(zoom.Id, TileBytes, col: 0));
        });
        var sha = AssetRouteFixture.Hex(TileBytes);
        static void Range(HttpContext http) => http.Request.Headers.Range = "bytes=0-0";
        Assert.Equal(200, (await f.GetAsync(WallId, sha, configure: Range)).Response.StatusCode);
        Assert.Equal(404, (await f.GetAsync(otherId, sha, configure: Range)).Response.StatusCode);
        await SetPublicAsync(otherId, true);
        Assert.Equal(200, (await f.GetAsync(otherId, sha, configure: Range)).Response.StatusCode);
    }

    [Fact]
    public async Task WithdrawingWallDuringFileResolution_RefusesTheFile()
    {
        await OpenAsync();
        var store = Substitute.For<ICaptureFileStore>();
        store.ResolvePhysicalPath(Arg.Any<string>()).Returns(call =>
        {
            SetPublicAsync(WallId, false).GetAwaiter().GetResult();
            return f.CaptureFiles.ResolvePhysicalPath(call.Arg<string>());
        });

        await using var db = f.Harness.CreateContext();
        Assert.Null(await PublicScanFiles.FindAsync(db, Reads, store, WallId, ContentHash.Of(TileBytes)!, default));
        store.Received(1).ResolvePhysicalPath(Arg.Any<string>());
    }

    private async Task OpenAsync()
    {
        await SeedAsync(f);
        await SetPublicAsync(WallId, true);
        f.Caller = null;
    }

    private Task SetPublicAsync(Guid wallId, bool isPublic) => ChangeAsync(f, async db =>
    {
        (await db.Walls.IgnoreQueryFilters().SingleAsync(w => w.Id == wallId)).IsPublic = isPublic;
    });

    private async Task<WallScanFile> TileAsync(Guid zoomId, byte[] bytes, int col) => new()
    {
        Kind = WallScanFileKind.Tile, ZoomId = zoomId, Level = 2, Col = col, ContentType = "image/webp",
        StoredPath = await f.CaptureFiles.SaveAsync(bytes, ".bin", default), SizeBytes = bytes.Length, Sha256 = ContentHash.Of(bytes),
    };

    private Task<DefaultHttpContext> GetAsync(byte[] bytes, string method = "GET", Action<HttpContext>? configure = null) =>
        f.GetAsync(WallId, AssetRouteFixture.Hex(bytes), method: method, configure: configure);
}
