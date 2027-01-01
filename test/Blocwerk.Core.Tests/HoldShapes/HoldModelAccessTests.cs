// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;
using static Blocwerk.Core.Tests.WallProducts.WallProductScene;

namespace Blocwerk.Core.Tests.HoldShapes;

/// <summary>Who reads a wall's shape: whoever may see the wall, and an app admin while it waits in the queue.</summary>
public sealed class HoldModelAccessTests
{
    private const string Token = "share me";

    [Fact]
    public async Task APublicVisitor_ReadsAPublicWallsShape_AndNoneOfAPrivateOne()
    {
        using var s = await HoldModelScene.CreateAsync();
        var sha = await LinkAsync(s);
        s.Wall.H.ActingUser = null!;
        Assert.Null(await s.Service().ModelAsync(s.WallId, s.ProductId, sha, null));

        await SetAsync(s, w => w.IsPublic = true);

        Assert.NotNull(await s.Service().ModelAsync(s.WallId, s.ProductId, sha, null));
        Assert.Null(await s.Service().ModelAsync(s.Wall.OtherWallId, s.ProductId, sha, null));
    }

    [Fact]
    public async Task AShareLink_ReadsWithItsToken_Only()
    {
        using var s = await HoldModelScene.CreateAsync();
        var sha = await LinkAsync(s);
        await SetAsync(s, w => w.ShareToken = Token);
        s.Wall.H.ActingUser = null!;

        Assert.NotNull(await s.Service().ModelAsync(s.WallId, s.ProductId, sha, Token));
        Assert.Null(await s.Service().ModelAsync(s.WallId, s.ProductId, sha, "another"));
    }

    [Fact]
    public async Task TheWallsTablet_Reads()
    {
        using var s = await HoldModelScene.CreateAsync();
        var sha = await LinkAsync(s);

        Assert.NotNull(await s.Service(kiosk: true).ModelAsync(s.WallId, s.ProductId, sha, null));
    }

    [Fact]
    public async Task AnAppAdminWhoMayNotSeeTheWall_ReadsWhileItWaits_Only()
    {
        using var s = await HoldModelScene.CreateAsync();
        var sha = await LinkAsync(s);
        var admin = new User { Identifier = "admin@test", DisplayName = "Admin" };
        await using (var db = s.Wall.H.CreateContext())
        {
            db.Users.Add(admin);
            await db.SaveChangesAsync();
        }

        s.Wall.H.ActingUser = admin;
        Assert.Null(await s.Service().ModelAsync(s.WallId, s.ProductId, sha, null));
        await HoldProductServiceTests.MakeAppAdminAsync(s.Wall.H, admin);
        Assert.NotNull(await s.Service().ModelAsync(s.WallId, s.ProductId, sha, null));

        var queue = await (await HoldModelServiceTests.AdminAsync(s)).ModelChangesAsync();
        await (await HoldModelServiceTests.AdminAsync(s)).DeclineModelAsync(queue[0].ModelId, queue[0].Version);

        Assert.Null(await s.Service().ModelAsync(s.WallId, s.ProductId, sha, null));
    }

    private static async Task<string> LinkAsync(HoldModelScene s) =>
        (await s.Service().SetModelAsync(s.WallId, s.ProductId, A, HoldModelScene.Glb())).Models.Single().Sha256;

    private static async Task SetAsync(HoldModelScene s, Action<Wall> change)
    {
        await using var db = s.Wall.H.CreateContext();
        change(await db.Walls.IgnoreQueryFilters().SingleAsync(w => w.Id == s.WallId));
        await db.SaveChangesAsync();
    }
}
