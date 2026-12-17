// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Assets.DataDocs;
using Blocwerk.Core.Tests.Demo;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Access;

/// <summary>Who the share-token grant answers for: the wall's own token, another wall's token, no token, a demo wall.</summary>
public sealed class WallReadGrantMatrixTests
{
    private const string Token = "grant-token";

    [Fact]
    public async Task TheWallsOwnToken_GrantsAReadAsAnOutsider()
    {
        using var h = new WallTestHarness();
        await SeedAsync(h);
        await using var db = h.CreateContext();

        var grant = await WallReadGrants.ForShareTokenAsync(db.Walls, h.WallId, Token);

        Assert.Equal(new WallReadGrant(WallReadGrantKind.ShareToken, h.WallId, DocumentAudience.Outsider), grant);
        Assert.True(grant.IsGranted);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task NoToken_GrantsNothing_EvenOnAWallWithoutAShareLink(string? token)
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync();
        await using var db = h.CreateContext();
        Assert.Null((await db.Walls.IgnoreQueryFilters().SingleAsync(w => w.Id == h.WallId)).ShareToken);

        var grant = await WallReadGrants.ForShareTokenAsync(db.Walls, h.WallId, token);

        Assert.Equal(WallReadGrant.Denied(h.WallId), grant);
        Assert.False(await db.Walls.SharedWith(token).AnyAsync());
        Assert.False(await db.Walls.SharedWith(h.WallId, token).AnyAsync());
        Assert.False(await db.Boulders.OnSharedWall(token).AnyAsync());
        Assert.False(await db.BetaVideos.OnSharedWall(token).AnyAsync());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("another-token")]
    public async Task NoToken_OrAnotherWallsToken_GrantsNothing(string? token)
    {
        using var h = new WallTestHarness();
        await SeedAsync(h);
        await using var db = h.CreateContext();

        var grant = await WallReadGrants.ForShareTokenAsync(db.Walls, h.WallId, token);

        Assert.Equal(WallReadGrant.Denied(h.WallId), grant);
        Assert.False(grant.IsGranted);
    }

    [Fact]
    public async Task TheTokenOfOneWall_DoesNotOpenAnotherWall()
    {
        using var h = new WallTestHarness();
        await SeedAsync(h);
        await using var db = h.CreateContext();
        var other = Guid.NewGuid();

        var grant = await WallReadGrants.ForShareTokenAsync(db.Walls, other, Token);

        Assert.Equal(WallReadGrant.Denied(other), grant);
    }

    [Fact]
    public async Task ADemoWall_IsReadByItsTokenLikeAnyShareLink()
    {
        using var h = new WallTestHarness();
        await SeedAsync(h);
        await DemoWallClosureTests.MarkDemoAsync(h);
        await using var db = h.CreateContext();

        var grant = await WallReadGrants.ForShareTokenAsync(db.Walls, h.WallId, Token);

        Assert.Equal(WallReadGrantKind.ShareToken, grant.Kind);
    }

    [Fact]
    public void ThePublicKind_IsNotIssuedByTheShareTokenCheck()
    {
        Assert.NotEqual(WallReadGrantKind.Public, WallReadGrant.Denied(Guid.Empty).Kind);
        Assert.False(new WallReadGrant(WallReadGrantKind.None, Guid.Empty).IsGranted);
        Assert.True(new WallReadGrant(WallReadGrantKind.Public, Guid.Empty).IsGranted);
    }

    private static async Task SeedAsync(WallTestHarness h)
    {
        await h.SeedWallAsync();
        await using var db = h.CreateContext();
        await db.Walls.IgnoreQueryFilters().Where(w => w.Id == h.WallId)
            .ExecuteUpdateAsync(x => x.SetProperty(w => w.ShareToken, Token));
    }
}
