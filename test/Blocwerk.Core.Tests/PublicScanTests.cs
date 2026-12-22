// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Public;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.HybridZoom;
using Blocwerk.Core.Services.ScanView;
using Blocwerk.Core.Tests.Public;
using Blocwerk.Web.Components.Shared;
using Blocwerk.Web.Endpoints;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.JSInterop;
using NSubstitute;
using static Blocwerk.Core.Tests.ScanViewSeed;

namespace Blocwerk.Core.Tests;

public sealed class PublicScanTests : IDisposable
{
    private readonly AssetRouteFixture f = new();

    private Guid WallId => f.Harness.WallId;

    private PublicOnlyDbContextFactory Reads => new(f.Harness.RootContextFactory, f.PublicWalls);

    public void Dispose() => f.Dispose();

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LensAndTile_ShareThePublicReadLimit(bool signedIn)
    {
        await OpenAsync(signedIn);
        await using var server = await PublicReadPipeline.StartAsync(f.PublicWalls, services =>
        {
            f.AddServices(services);
            services.AddSingleton(Reads).AddSingleton<IScanViewService, ScanViewService>();
            services.AddSingleton(new AnonymousReadRateLimiter(2, 1, TimeSpan.FromHours(1)));
        }, app =>
        {
            app.MapScanView();
            app.MapAssets();
        });
        var path = $"/api/walls/{WallId}/";
        async Task<int> ReadAsync(string suffix)
        {
            using var request = signedIn ? PublicReadPipeline.As(f.Caller!.Id.ToString(), path + suffix) : new HttpRequestMessage(HttpMethod.Get, path + suffix);
            using var response = await server.Client.SendAsync(request);
            return (int)response.StatusCode;
        }

        Assert.Equal(200, await ReadAsync("scan-view"));
        Assert.Equal(200, await ReadAsync("a/" + AssetRouteFixture.Hex(TileBytes)));
        Assert.Equal(429, await ReadAsync("scan-view"));
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(false, true)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public async Task GuestWallAndBoulderViewers_ShowTilesAndLens(bool signedIn, bool boulder)
    {
        await OpenAsync(signedIn);
        var reader = new PublicGuestReader(Reads, f.Harness.RootContextFactory, f.CurrentUser, f.Kiosk);
        Assert.True(await reader.IsGuestAsync(WallId, null));
        await using var db = f.Harness.CreateContext();
        var id = await db.Boulders.Where(b => b.WallId == WallId && !b.IsDraft).Select(b => b.Id).FirstAsync();
        var page = Assert.IsType<PublicGuestPage>(await reader.ReadAsync(WallId, boulder ? id : null));
        var html = await RenderAsync(page, boulder);

        Assert.Contains("data-bw-scan", html);
        Assert.Contains(AssetRouteFixture.Hex(TileBytes), html);
        Assert.Contains($"/api/walls/{WallId}/scan-view", html);
        Assert.Equal(boulder, html.Contains("data-lens-overlay=\"true\"", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LiveDocumentAndEachFile_KeepScanBytesOutOfOfflineCaches(bool signedIn)
    {
        await OpenAsync(signedIn);
        foreach (var bytes in new[] { TileBytes, ChunkBytes, TextureBytes })
        {
            var get = await FileAsync(bytes);
            Assert.Equal(200, get.Response.StatusCode);
            Assert.Equal(bytes, AssetRouteFixture.Body(get));
            Assert.Equal("no-store", get.Response.Headers.CacheControl.ToString());
            Assert.Empty(get.Response.Headers.ETag.ToString());
            Assert.Equal(200, (await FileAsync(bytes, "HEAD")).Response.StatusCode);
            Assert.Equal(200, (await FileAsync(bytes, "GET", "*")).Response.StatusCode);
        }

        Assert.Equal(200, await DocumentAsync());
    }

    [Theory]
    [InlineData("private")]
    [InlineData("maintenance")]
    [InlineData("closed")]
    public async Task Withdrawal_RefusesKeptHashesAndLens(string reason)
    {
        await OpenAsync();
        if (reason == "closed")
        {
            f.PublicWalls = PublicWallsSwitch.Off;
        }
        else
        {
            Assert.Equal(200, await DocumentAsync());
            await ChangeAsync(f, async db =>
            {
                var wall = await db.Walls.SingleAsync(w => w.Id == WallId);
                wall.IsPublic = reason != "private";
                wall.UnderMaintenance = reason == "maintenance";
            });
        }

        await RefusedAsync();
    }

    [Fact]
    public async Task ReplacedPhoto_AndAnotherPublicWall_RefuseTheOriginalHashes()
    {
        await OpenAsync();
        Assert.Equal(200, (await FileAsync(TileBytes)).Response.StatusCode);
        await ChangeAsync(f, async db =>
        {
            db.WallPanels.Add(new WallPanel { WallId = WallId, Generation = 2, Photo = [7, 5, 3] });
            (await db.Walls.IgnoreQueryFilters().SingleAsync(w => w.Id == f.Seeded.OtherWallId)).IsPublic = true;
        });
        Assert.Equal(404, (await FileAsync(TileBytes)).Response.StatusCode);
        Assert.Equal(404, await DocumentAsync());
        foreach (var bytes in new[] { TileBytes, ChunkBytes, TextureBytes })
        {
            Assert.Equal(404, (await f.GetAsync(f.Seeded.OtherWallId, AssetRouteFixture.Hex(bytes))).Response.StatusCode);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task UnappliedOrUndoneMesh_IsNotServed(bool undone)
    {
        await OpenAsync();
        Assert.Equal(200, (await FileAsync(ChunkBytes)).Response.StatusCode);
        await ChangeAsync(f, async db =>
        {
            var session = new WallUpdateSession { WallId = WallId, Status = undone ? WallUpdateSessionStatus.Promoted : WallUpdateSessionStatus.Open };
            db.Add(session);
            (await db.WallScanMeshes.SingleAsync()).UpdateSessionId = session.Id;
            if (undone)
            {
                db.Add(new WallUpdateRecord { WallId = WallId, SessionId = session.Id, UndoneAt = DateTimeOffset.UtcNow });
            }
        });
        Assert.Equal(200, (await FileAsync(TileBytes)).Response.StatusCode);
        Assert.Equal(404, (await FileAsync(ChunkBytes)).Response.StatusCode);
        Assert.Equal(404, (await FileAsync(TextureBytes, "HEAD")).Response.StatusCode);
    }

    [Fact]
    public async Task ShareKeysGuestAndTablet_DoNotGainAPublicGrant()
    {
        await OpenAsync();
        Assert.Equal(200, await DocumentAsync());
        foreach (var principal in new[] { DeviceKeyTestPrincipals.Plain(), DeviceKeyTestPrincipals.Device() })
        {
            Assert.Equal(404, await DocumentAsync(h => h.User = principal));
            Assert.Equal(404, (await f.GetAsync(WallId, AssetRouteFixture.Hex(TileBytes), configure: h => h.User = principal)).Response.StatusCode);
        }

        Assert.Equal(404, await DocumentAsync(h => h.Request.QueryString = new QueryString("?token=" + AssetRouteFixture.ShareToken)));
        Assert.Equal(404, (await f.GetAsync(WallId, AssetRouteFixture.Hex(TileBytes), token: AssetRouteFixture.ShareToken)).Response.StatusCode);
        f.Caller = await AddMemberAsync(f, WallRole.Guest);
        await RefusedAsync();
        f.Caller = null;
        f.BindKiosk(WallId);
        await RefusedAsync();
    }

    private async Task RefusedAsync()
    {
        Assert.Equal(404, await DocumentAsync(h => h.Request.Headers.IfNoneMatch = "*"));
        foreach (var bytes in new[] { TileBytes, TextureBytes, ChunkBytes })
        {
            foreach (var method in new[] { "GET", "HEAD" })
            {
                Assert.Equal(404, (await FileAsync(bytes, method, $"\"{AssetRouteFixture.Hex(bytes)}\"")).Response.StatusCode);
            }
        }
    }

    private async Task OpenAsync(bool signedIn = false)
    {
        await SeedAsync(f);
        await ChangeAsync(f, async db =>
        {
            (await db.Walls.SingleAsync(w => w.Id == WallId)).IsPublic = true;
            f.Caller = signedIn ? await db.Users.SingleAsync(u => u.Identifier == "stranger@test") : null;
        });
    }

    private Task<DefaultHttpContext> FileAsync(byte[] bytes, string method = "GET", string? etag = null) =>
        f.GetAsync(WallId, AssetRouteFixture.Hex(bytes), method: method, configure: h => h.Request.Headers.IfNoneMatch = etag);

    private ServiceProvider Services() => new ServiceCollection().AddLogging()
        .AddSingleton(Substitute.For<IJSRuntime>()).AddSingleton(new HybridZoomOptions())
        .AddSingleton<IDbContextFactory<BlocwerkDbContext>>(f.Harness.DbContextFactory)
        .AddSingleton(f.CurrentUser).AddSingleton(f.Kiosk).AddSingleton(f.KioskKeys).AddSingleton(Reads)
        .AddSingleton<IScanViewService, ScanViewService>().BuildServiceProvider();

    private async Task<int> DocumentAsync(Action<HttpContext>? configure = null)
    {
        await using var services = Services();
        var http = new DefaultHttpContext { RequestServices = services };
        http.Request.Method = "GET";
        configure?.Invoke(http);
        var result = await ScanViewEndpoint.HandleAsync(WallId, http.User, http, services.GetRequiredService<IScanViewService>(), default);
        await result.ExecuteAsync(http);
        return http.Response.StatusCode;
    }

    private async Task<string> RenderAsync(PublicGuestPage page, bool boulder)
    {
        await using var services = Services();
        await using var renderer = new HtmlRenderer(services, NullLoggerFactory.Instance);
        RenderFragment viewer = builder =>
        {
            builder.OpenComponent<MultiPanelViewer>(0);
            builder.AddAttribute(1, nameof(MultiPanelViewer.WallId), WallId);
            builder.AddAttribute(2, nameof(MultiPanelViewer.Panels), page.Panels);
            builder.AddAttribute(3, nameof(MultiPanelViewer.LensOverlay), boulder);
            builder.AddAttribute(4, nameof(MultiPanelViewer.HoldsProvider), (Func<Guid, Task<IReadOnlyList<PanelHold>>>)(id => Task.FromResult(page.OnPanel(id))));
            if (boulder)
            {
                builder.AddAttribute(5, nameof(MultiPanelViewer.HoldsByPanel), page.Panels.ToDictionary(p => p.Id, p => page.OnPanel(p.Id)));
            }

            builder.CloseComponent();
        };
        return await renderer.Dispatcher.InvokeAsync(async () =>
        {
            var root = await renderer.RenderComponentAsync<CascadingValue<PublicGuestPage>>(ParameterView.FromDictionary(
                new Dictionary<string, object?> { ["Value"] = page, ["ChildContent"] = viewer }));
            return root.ToHtmlString();
        });
    }
}
