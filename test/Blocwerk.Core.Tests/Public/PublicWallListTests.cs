// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using System.Text.Json;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Public;
using Blocwerk.Web.Endpoints;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Public;

/// <summary>
/// The list of public walls: public walls only, by name, with a private wall never in it (not on a page boundary either),
/// nothing about people in what it answers, a cap on the page size and on the pages, no route at all while the switch is
/// off, and a short public cache with no cookie and 30 requests a minute while it is on.
/// </summary>
public sealed class PublicWallListTests
{
    [Fact]
    public async Task TheList_HoldsPublicWallsOnly_ByName_WithTheCoverPhotosSha()
    {
        using var h = new WallTestHarness();
        var ids = await SeedAsync(h, "Cellar", "Attic", "Barn");

        var page = await List(h).PageAsync(0, 20);

        Assert.Equal(["Attic", "Barn", "Cellar"], page.Walls.Select(w => w.Name).ToList());
        Assert.Equal(ids.Order().ToArray(), page.Walls.Select(w => w.Id).Order().ToArray());
        Assert.Equal(Blocwerk.Core.Assets.ContentHash.ToHex(Blocwerk.Core.Assets.ContentHash.Of(new byte[] { 7, 7 })), page.Walls[0].PhotoSha);
        Assert.Null(page.NextPage);
    }

    [Fact]
    public async Task APrivateWall_IsOnNoPage_AndNeverTheOneExtraRowOfAPageBoundary()
    {
        using var h = new WallTestHarness();
        await SeedAsync(h, "A", "C", "E");
        await AddWallAsync(h, "B private", isPublic: false);
        await AddWallAsync(h, "D private", isPublic: false);
        var list = List(h);

        var seen = new List<string>();
        int? next = 0;
        var pages = 0;
        while (next is { } page)
        {
            var answer = await list.PageAsync(page, 1);
            seen.AddRange(answer.Walls.Select(w => w.Name));
            next = answer.NextPage;
            pages++;
        }

        Assert.Equal(["A", "C", "E"], seen);
        Assert.Equal(3, pages);
    }

    [Fact]
    public async Task ADemoWall_AWallInUpdateMode_AreNotListed_AndAWallWithoutAPhotoHasNoSha()
    {
        using var h = new WallTestHarness();
        var ids = await SeedAsync(h, "Demo", "Updating", "Plain");
        await using (var db = h.CreateContext())
        {
            await db.Walls.IgnoreQueryFilters().Where(w => w.Id == ids[0]).ExecuteUpdateAsync(u => u.SetProperty(w => w.IsDemo, true));
            await db.Walls.IgnoreQueryFilters().Where(w => w.Id == ids[1]).ExecuteUpdateAsync(u => u.SetProperty(w => w.UnderMaintenance, true));
            await db.Walls.IgnoreQueryFilters().Where(w => w.Id == ids[2]).ExecuteUpdateAsync(u => u.SetProperty(w => w.Photo, (byte[]?)null));
        }

        var wall = Assert.Single((await List(h).PageAsync(0, 20)).Walls);

        Assert.Equal(("Plain", null), (wall.Name, wall.PhotoSha));
    }

    [Fact]
    public void TheRoute_IsOpenToAnybody_ReadOnly_AndLimitedPerAddress()
    {
        var endpoint = Assert.Single(ApiSurfaceAuthorizationTests.AllEndpoints().Where(e => e.RoutePattern.RawText == PublicWallListEndpoint.Route));

        Assert.NotNull(endpoint.Metadata.GetMetadata<Microsoft.AspNetCore.Authorization.IAllowAnonymous>());
        Assert.Equal(["GET"], endpoint.Metadata.GetMetadata<Microsoft.AspNetCore.Routing.HttpMethodMetadata>()!.HttpMethods.ToList());
        Assert.Equal(
            PublicWallListRateLimit.Policy,
            endpoint.Metadata.GetMetadata<Microsoft.AspNetCore.RateLimiting.EnableRateLimitingAttribute>()?.PolicyName);
    }

    [Fact]
    public async Task TheAnswer_CarriesIdNameAndPhotoOnly()
    {
        using var h = new WallTestHarness();
        await SeedAsync(h, "Attic");

        var json = JsonSerializer.Serialize(await List(h).PageAsync(0, 20), JsonSerializerOptions.Web);
        using var document = JsonDocument.Parse(json);

        Assert.Equal(["nextPage", "walls"], document.RootElement.EnumerateObject().Select(p => p.Name).Order().ToList());
        Assert.Equal(
            ["id", "name", "photoSha"],
            document.RootElement.GetProperty("walls")[0].EnumerateObject().Select(p => p.Name).Order().ToList());
        Assert.DoesNotContain(h.Owner.Id.ToString(), json, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ThePageSizeAndThePages_AreCapped()
    {
        using var h = new WallTestHarness();
        await SeedAsync(h, Enumerable.Range(0, PublicWallList.MaxPageSize + 5).Select(i => $"Wall {i:000}").ToArray());
        var list = List(h);

        var large = await list.PageAsync(0, 10_000);
        var none = await list.PageAsync(-3, 0);
        var last = await list.PageAsync(10_000, 1);

        Assert.Equal(PublicWallList.MaxPageSize, large.Walls.Count);
        Assert.Equal(1, large.NextPage);
        Assert.Equal("Wall 000", Assert.Single(none.Walls).Name);
        Assert.Equal($"Wall {PublicWallList.MaxPage:000}", Assert.Single(last.Walls).Name);
        Assert.Null(last.NextPage);
    }

    [Fact]
    public async Task WithTheSwitchOff_TheListIsEmpty_AndThereIsNoSuchRoute_TheAnswerIsAnUnknownPaths()
    {
        using var h = new WallTestHarness();
        await SeedAsync(h, "Attic");
        await using var server = await ServerAsync(h, PublicWallsSwitch.Off);

        using var list = await server.Client.GetAsync("/api/v1/public-walls");
        using var bad = await server.Client.GetAsync("/api/v1/public-walls?page=abc");
        using var unknown = await server.Client.GetAsync("/api/v1/no-such-route");

        Assert.Empty((await List(h, PublicWallsSwitch.Off).PageAsync(0, 20)).Walls);
        foreach (var response in new[] { list, bad })
        {
            Assert.Equal(unknown.StatusCode, response.StatusCode);
            Assert.Equal(await unknown.Content.ReadAsStringAsync(), await response.Content.ReadAsStringAsync());
            Assert.Equal(
                unknown.Headers.Select(x => x.Key).Order().ToList(),
                response.Headers.Select(x => x.Key).Order().ToList());
        }

        Assert.Equal(HttpStatusCode.NotFound, unknown.StatusCode);
    }

    [Fact]
    public async Task WithTheSwitchOn_TheRouteAnswersThePage_ForAShortPublicCache()
    {
        using var h = new WallTestHarness();
        await SeedAsync(h, "Attic", "Barn");
        await using var server = await ServerAsync(h, PublicWallsSwitch.On);

        using var response = await server.Client.GetAsync("/api/v1/public-walls?limit=1");
        var page = JsonSerializer.Deserialize<PublicWallListPage>(await response.Content.ReadAsStringAsync(), JsonSerializerOptions.Web)!;

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("Attic", Assert.Single(page.Walls).Name);
        Assert.Equal(1, page.NextPage);
        Assert.Equal("public, max-age=300", response.Headers.CacheControl?.ToString());
    }

    [Fact]
    public async Task TheCachedAnswer_NeverCarriesACallersCookie_EvenWhenTheirSessionIsRenewedOnThisRequest()
    {
        using var h = new WallTestHarness();
        await SeedAsync(h, "Attic");
        await using var server = await ServerAsync(h, PublicWallsSwitch.On);

        using var list = await server.Client.SendAsync(PublicReadPipeline.As("sliding", "/api/v1/public-walls"));
        using var control = await server.Client.SendAsync(PublicReadPipeline.As("sliding", "/api/v1/no-such-route"));

        Assert.Equal(HttpStatusCode.OK, list.StatusCode);
        Assert.False(list.Headers.Contains("Set-Cookie"));
        Assert.Equal("public, max-age=300", list.Headers.CacheControl?.ToString());

        // The control: the same caller's renewal does reach a response that is not this one.
        Assert.True(control.Headers.Contains("Set-Cookie"));
    }

    [Fact]
    public async Task TheThirtyFirstRequestOfAMinute_FromOneAddress_Is429_WithRetryAfter()
    {
        using var h = new WallTestHarness();
        await SeedAsync(h, "Attic");
        await using var server = await ServerAsync(h, PublicWallsSwitch.On);

        for (var i = 0; i < PublicWallListRateLimit.PerWindow; i++)
        {
            using var ok = await server.Client.GetAsync("/api/v1/public-walls");
            Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        }

        using var refused = await server.Client.GetAsync("/api/v1/public-walls");

        Assert.Equal(HttpStatusCode.TooManyRequests, refused.StatusCode);
        Assert.Equal(TimeSpan.FromSeconds(60), refused.Headers.RetryAfter?.Delta);
        Assert.NotEqual("public, max-age=300", refused.Headers.CacheControl?.ToString());
    }

    private static Task<PublicReadPipeline> ServerAsync(WallTestHarness h, PublicWallsSwitch publicWalls) =>
        PublicReadPipeline.StartAsync(
            publicWalls,
            services =>
            {
                services.AddPublicWallListRateLimit();
                services.AddSingleton(List(h, publicWalls));
                services.AddSingleton(Substitute.For<IKioskContext>());
                services.AddSingleton(Substitute.For<ICurrentUserService>());
            },
            app => app.MapPublicWallList(publicWalls));

    private static PublicWallList List(WallTestHarness h, PublicWallsSwitch? publicWalls = null) =>
        new(new PublicOnlyDbContextFactory(h.RootContextFactory, publicWalls ?? PublicWallsSwitch.On));

    // The harness's own wall stays private; each named wall is public.
    private static async Task<List<Guid>> SeedAsync(WallTestHarness h, params string[] names)
    {
        await h.SeedWallAsync(holdCount: 0);
        var ids = new List<Guid>();
        foreach (var name in names)
        {
            ids.Add(await AddWallAsync(h, name, isPublic: true));
        }

        return ids;
    }

    private static async Task<Guid> AddWallAsync(WallTestHarness h, string name, bool isPublic)
    {
        await using var db = h.CreateContext();
        var wall = new Wall { Name = name, OwnerId = h.Owner.Id, IsPublic = isPublic, Photo = [7, 7], PhotoContentType = "image/jpeg" };
        db.Walls.Add(wall);
        db.WallMembers.Add(new WallMember { WallId = wall.Id, UserId = h.Owner.Id, Role = Blocwerk.Core.Enums.WallRole.Admin });
        await db.SaveChangesAsync();
        return wall.Id;
    }
}
