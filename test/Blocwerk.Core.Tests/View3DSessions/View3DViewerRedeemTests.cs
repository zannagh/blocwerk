// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using Blocwerk.Authentication.View3D;
using Blocwerk.Core.Visits;

namespace Blocwerk.Core.Tests.View3DSessions;

/// <summary>
/// Opening a 3D view URL: the token is redeemed once into the Secure, HttpOnly, Lax <c>blocwerk-view3d</c> cookie and the
/// browser lands on the page without it; the cookie counts on the 3D page and its data only and is ignored everywhere
/// else; a visitor link's cookie is never touched; a used, late or other-wall token sets nothing; a member who left or
/// a revoked device key ends the view.
/// </summary>
public sealed class View3DViewerRedeemTests
{
    [Fact]
    public async Task TheToken_IsRedeemedOnce_IntoAScopedCookie()
    {
        using var harness = new WallTestHarness();
        var f = await View3DSessionFixture.CreateAsync(harness);
        var boulder = await VisitFixture.SeedBoulderAsync(harness, f.WallId);
        await using var host = await View3DViewerTestHost.StartAsync(f);
        var link = await f.CreateAsync(boulder);
        var url = $"/walls/{f.WallId}/3d?vt={Uri.EscapeDataString(link!.Token)}";

        var redeemed = await host.GetAsync(url);

        Assert.Equal(HttpStatusCode.Redirect, redeemed.StatusCode);
        Assert.Equal($"/walls/{f.WallId}/3d?boulder={boulder}", redeemed.Headers.Location!.OriginalString);
        var setCookie = string.Join(";", redeemed.Headers.GetValues("Set-Cookie")).ToLowerInvariant();
        Assert.Contains("httponly", setCookie);
        Assert.Contains("secure", setCookie);
        Assert.Contains("samesite=lax", setCookie);
        var cookie = View3DViewerTestHost.SetCookie(redeemed);

        Assert.Equal(f.WallId.ToString(), await View3DViewerTestHost.BodyAsync(await host.GetAsync($"/walls/{f.WallId}/3d", cookie)));
        Assert.Equal(HttpStatusCode.OK, (await host.GetAsync($"/api/walls/{f.WallId}/d/view3d/abc", cookie)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await host.GetAsync(url)).StatusCode);
    }

    [Fact]
    public async Task TheCookie_IsIgnoredOnEveryOtherPageWallAndApi()
    {
        using var harness = new WallTestHarness();
        var f = await View3DSessionFixture.CreateAsync(harness);
        await using var host = await View3DViewerTestHost.StartAsync(f);
        var cookie = await RedeemAsync(host, f);
        var other = Guid.NewGuid();

        foreach (var path in new[]
                 {
                     $"/walls/{f.WallId}", $"/walls/{other}/3d", $"/api/walls/{f.WallId}/d/boulders/abc",
                     $"/api/walls/{other}/d/view3d/abc", "/api/v1/me/profile",
                 })
        {
            var response = await host.GetAsync(path, cookie);
            Assert.Equal(HttpStatusCode.OK, response.StatusCode);
            Assert.Equal("none", await View3DViewerTestHost.BodyAsync(response));
        }
    }

    [Fact]
    public async Task AVisitorLinksCookie_IsNeverTouched()
    {
        using var harness = new WallTestHarness();
        var f = await View3DSessionFixture.CreateAsync(harness);
        await using var host = await View3DViewerTestHost.StartAsync(f);
        var visits = VisitFixture.Service(harness, new VisitTestClock(DateTimeOffset.UtcNow));
        var visitLink = await visits.CreateAsync(f.WallId);
        var grant = await visits.RedeemAsync(visitLink.Token, Guid.NewGuid());
        var http = new Microsoft.AspNetCore.Http.DefaultHttpContext();
        new Blocwerk.Authentication.Kiosk.VisitGrantCookie(View3DSessionFixture.Protection).Write(http, grant!);
        var visitCookie = http.Response.Headers.SetCookie.ToString().Split(';')[0];
        var link = await f.CreateAsync();

        var redeemed = await host.GetAsync($"/walls/{f.WallId}/3d?vt={Uri.EscapeDataString(link!.Token)}", visitCookie);

        Assert.Equal(HttpStatusCode.Redirect, redeemed.StatusCode);
        Assert.Null(View3DViewerTestHost.SetCookie(redeemed, Blocwerk.Authentication.Kiosk.VisitGrantCookie.Name));
        var both = visitCookie + "; " + View3DViewerTestHost.SetCookie(redeemed);
        Assert.Equal(f.WallId.ToString(), await View3DViewerTestHost.BodyAsync(await host.GetAsync($"/walls/{f.WallId}", both)));
    }

    [Fact]
    public async Task ARevokedDeviceKey_EndsTheView()
    {
        using var harness = new WallTestHarness();
        var f = await View3DSessionFixture.CreateAsync(harness);
        await using var host = await View3DViewerTestHost.StartAsync(f);
        var cookie = await RedeemAsync(host, f);

        await f.RevokeDeviceKeyAsync();

        Assert.Equal("none", await View3DViewerTestHost.BodyAsync(await host.GetAsync($"/walls/{f.WallId}/3d", cookie)));
    }

    [Fact]
    public async Task ALateOrOtherWallOrForgedToken_SetsNothing()
    {
        using var harness = new WallTestHarness();
        var f = await View3DSessionFixture.CreateAsync(harness);
        await using var host = await View3DViewerTestHost.StartAsync(f);
        var otherWall = await VisitFixture.SeedOtherWallAsync(harness);
        var late = await f.CreateAsync();
        var elsewhere = await f.CreateAsync();
        f.Clock.Advance(View3DSessionStore.RedeemWindow + TimeSpan.FromSeconds(1));
        var lateResponse = await host.GetAsync($"/walls/{f.WallId}/3d?vt={Uri.EscapeDataString(late!.Token)}");
        f.Clock.Advance(-(View3DSessionStore.RedeemWindow + TimeSpan.FromSeconds(1)));

        var wrongWall = await host.GetAsync($"/walls/{otherWall}/3d?vt={Uri.EscapeDataString(elsewhere!.Token)}");
        var forged = await host.GetAsync($"/walls/{f.WallId}/3d?vt=forged");

        foreach (var response in new[] { lateResponse, wrongWall, forged })
        {
            Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
            Assert.Null(View3DViewerTestHost.SetCookie(response));
        }
    }

    [Fact]
    public async Task AMemberWhoLeft_LosesTheView()
    {
        using var harness = new WallTestHarness();
        var f = await View3DSessionFixture.CreateAsync(harness);
        await using var host = await View3DViewerTestHost.StartAsync(f);
        var cookie = await RedeemAsync(host, f);

        await f.RemoveMemberAsync();

        Assert.Equal("none", await View3DViewerTestHost.BodyAsync(await host.GetAsync($"/walls/{f.WallId}/3d", cookie)));
    }

    [Fact]
    public async Task TheView_EndsAfterAnHour()
    {
        using var harness = new WallTestHarness();
        var f = await View3DSessionFixture.CreateAsync(harness);
        await using var host = await View3DViewerTestHost.StartAsync(f);
        var cookie = await RedeemAsync(host, f);

        f.Clock.Advance(View3DSessionStore.ViewLifetime);

        Assert.Equal("none", await View3DViewerTestHost.BodyAsync(await host.GetAsync($"/walls/{f.WallId}/3d", cookie)));
    }

    private static async Task<string> RedeemAsync(View3DViewerTestHost host, View3DSessionFixture f)
    {
        var link = await f.CreateAsync();
        var response = await host.GetAsync($"/walls/{f.WallId}/3d?vt={Uri.EscapeDataString(link!.Token)}");
        return View3DViewerTestHost.SetCookie(response)!;
    }
}
