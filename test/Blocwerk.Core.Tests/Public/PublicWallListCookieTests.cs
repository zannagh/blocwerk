// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using System.Security.Claims;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Public;
using Blocwerk.Web.Endpoints;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Blocwerk.Core.Tests.Public;

/// <summary>
/// The list of public walls is cached by shared caches, so it must never carry a caller's cookie. Tested with the real
/// cookie handler and a session that is due for its sliding renewal on exactly this request: the renewal reaches any
/// other response and never the list's.
/// </summary>
public sealed class PublicWallListCookieTests
{
    private const string Scheme = "Cookies";

    [Fact]
    public async Task ASessionRenewedOnTheListRequest_LeavesNoSetCookieOnTheCachedAnswer()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var clock = new MovableClock(new DateTimeOffset(2026, 12, 18, 9, 0, 0, TimeSpan.Zero));
        await using var app = await StartAsync(h, clock);
        var client = app.GetTestClient();
        using var signIn = await client.GetAsync("/test/sign-in");
        var cookie = signIn.Headers.GetValues("Set-Cookie").Single().Split(';')[0];

        // Past half of the session's eight hours: the handler renews the cookie on the next authenticated request.
        clock.Now += TimeSpan.FromHours(5);
        using var other = await client.SendAsync(WithCookie("/test/other", cookie));
        using var list = await client.SendAsync(WithCookie(PublicWallListEndpoint.Route, cookie));
        using var slashed = await client.SendAsync(WithCookie(PublicWallListEndpoint.Route + "/", cookie));

        Assert.Equal(HttpStatusCode.OK, other.StatusCode);
        Assert.True(other.Headers.Contains("Set-Cookie"), "the control request did not renew the session: the test proves nothing");
        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        Assert.Equal(PublicWallListEndpoint.CacheControl, list.Headers.CacheControl?.ToString());
        Assert.False(list.Headers.Contains("Set-Cookie"));
        Assert.False(slashed.Headers.Contains("Set-Cookie"));
    }

    private static HttpRequestMessage WithCookie(string path, string cookie)
    {
        var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add("Cookie", cookie);
        return request;
    }

    // The app's order: the list's cookie guard, the rate limiter, authentication, authorization, then the routes.
    private static async Task<WebApplication> StartAsync(WallTestHarness h, MovableClock clock)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production", ContentRootPath = AppContext.BaseDirectory });
        builder.WebHost.UseTestServer();
        builder.Services.AddAuthentication(Scheme).AddCookie(Scheme, options =>
        {
            options.SlidingExpiration = true;
            options.ExpireTimeSpan = TimeSpan.FromHours(8);
            options.TimeProvider = clock;
        });
        builder.Services.AddAuthorization();
        builder.Services.AddPublicWallListRateLimit();
        builder.Services.AddSingleton(new PublicWallList(new PublicOnlyDbContextFactory(h.RootContextFactory, PublicWallsSwitch.On)));
        var app = builder.Build();
        app.UsePublicWallListWithoutCookies(PublicWallsSwitch.On);
        app.UseRateLimiter();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapGet("/test/sign-in", (HttpContext http) => http.SignInAsync(
            Scheme, new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.Name, "x")], Scheme))));
        app.MapGet("/test/other", () => "ok").RequireAuthorization();
        app.MapPublicWallList(PublicWallsSwitch.On);
        await app.StartAsync();
        return app;
    }
}
