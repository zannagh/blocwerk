// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Configuration;
using Blocwerk.Web.Controllers;
using Blocwerk.Web.Endpoints;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace Blocwerk.Core.Tests.Demo;

/// <summary>
/// <c>GET /api/v1/demo</c>: the configured wall's id, name and share token, only while that wall is marked as the demo and
/// has no member, to anybody, rate limited per address and never cached.
/// </summary>
public sealed class DemoControllerTests
{
    [Fact]
    public async Task TheDemoWall_IsAnswered_WithItsShareToken()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync();
        await DemoWallClosureTests.MarkDemoAsync(h);
        await RemoveMembersAsync(h);
        var token = await ShareTokenAsync(h, "demo-token");

        var (result, http) = await GetAsync(h, h.WallId.ToString());

        var body = Assert.IsType<DemoWallResponse>(Assert.IsType<OkObjectResult>(result).Value);
        Assert.Equal((h.WallId, token), (body.WallId, body.ReadToken));
        Assert.False(string.IsNullOrEmpty(body.Name));
        Assert.Equal("no-store", http.Response.Headers.CacheControl.ToString());
    }

    [Fact]
    public async Task NoSetting_AWallNotMarkedAsDemo_OrNoShareToken_Is404()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync();
        await ShareTokenAsync(h, "real-wall");

        Assert.IsType<NotFoundResult>((await GetAsync(h, null)).Result);
        Assert.IsType<NotFoundResult>((await GetAsync(h, h.WallId.ToString())).Result);

        await DemoWallClosureTests.MarkDemoAsync(h);
        await ShareTokenAsync(h, null);
        Assert.IsType<NotFoundResult>((await GetAsync(h, h.WallId.ToString())).Result);
        Assert.IsType<NotFoundResult>((await GetAsync(h, Guid.NewGuid().ToString())).Result);
    }

    [Fact]
    public async Task ADemoFlag_OnAWallWithAMember_IsNotServed()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync();
        await DemoWallClosureTests.MarkDemoAsync(h);
        await ShareTokenAsync(h, "real-wall");

        Assert.IsType<NotFoundResult>((await GetAsync(h, h.WallId.ToString())).Result);
    }

    [Fact]
    public async Task ACopiedDemoWall_IsServed()
    {
        using var h = new WallTestHarness();
        await DemoSourceScenario.SeedAsync(h);
        var copy = await DemoSourceScenario.CopyAsync(h);

        var body = Assert.IsType<OkObjectResult>((await GetAsync(h, copy.WallId.ToString())).Result).Value;

        Assert.Equal(copy.ShareToken, Assert.IsType<DemoWallResponse>(body).ReadToken);
        Assert.IsType<NotFoundResult>((await GetAsync(h, h.WallId.ToString())).Result);
    }

    [Theory]
    [InlineData("not-a-guid")]
    [InlineData("00000000-0000-0000-0000-000000000000")]
    public void AValueThatIsNotAWallId_StopsTheStart(string value)
    {
        Assert.Throws<InvalidOperationException>(() => Settings(value));
        Assert.Null(Settings("  ").DemoWallId);
    }

    [Fact]
    public void TheRoute_IsAnonymous_ReadOnly_AndRateLimitedPerAddress()
    {
        var endpoint = Assert.Single(ApiSurfaceAuthorizationTests.AllEndpoints().Where(e => e.RoutePattern.RawText == "api/v1/demo"));

        Assert.NotNull(endpoint.Metadata.GetMetadata<IAllowAnonymous>());
        Assert.NotNull(endpoint.Metadata.GetMetadata<IAuthorizeData>());
        Assert.Equal(["GET"], endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods);
        Assert.Equal(DemoRateLimit.Policy, endpoint.Metadata.GetMetadata<EnableRateLimitingAttribute>()?.PolicyName);
    }

    private static BlocwerkSettings Settings(string? demoWallId) =>
        new(new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Blocwerk:DemoWallId"] = demoWallId })
            .Build());

    private static async Task RemoveMembersAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        await db.WallMembers.Where(m => m.WallId == h.WallId).ExecuteDeleteAsync();
    }

    private static async Task<string?> ShareTokenAsync(WallTestHarness h, string? token)
    {
        await using var db = h.CreateContext();
        await db.Walls.IgnoreQueryFilters().Where(w => w.Id == h.WallId).ExecuteUpdateAsync(x => x.SetProperty(w => w.ShareToken, token));
        return token;
    }

    private static async Task<(IActionResult Result, HttpContext Http)> GetAsync(WallTestHarness h, string? demoWallId)
    {
        var http = new DefaultHttpContext();
        var controller = new DemoController(h.DbContextFactory, Settings(demoWallId))
        {
            ControllerContext = new ControllerContext { HttpContext = http },
        };
        return (await controller.Get(CancellationToken.None), http);
    }
}
