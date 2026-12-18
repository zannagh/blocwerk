// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Access;

/// <summary>
/// A context stamped <c>PublicOnly</c> reads public walls and nothing else, with no predicate of its own: the wall filter
/// answers it, whatever the current user is. Nothing makes a wall public in the product yet, so the tests make one by hand.
/// </summary>
public sealed class PublicOnlyContextTests
{
    [Fact]
    public async Task APublicOnlyContext_QueriedWithoutPredicates_SeesOnlyPublicWalls_AndWhatTheyOwn()
    {
        using var h = new WallTestHarness();
        var (privateId, publicId) = await SeedAsync(h);
        await using var db = PublicOnly(h);

        Assert.Equal([publicId], await db.Walls.Select(w => w.Id).ToListAsync());
        Assert.Equal([publicId], await db.Walls.SelectMany(w => w.Holds).Select(x => x.WallId).Distinct().ToListAsync());
        Assert.Equal(2, await db.Walls.SelectMany(w => w.Holds).CountAsync());
        Assert.DoesNotContain(privateId, await db.Walls.Select(w => w.Id).ToListAsync());
    }

    [Fact]
    public async Task ACurrentUser_DoesNotOpenAPublicOnlyContext()
    {
        using var h = new WallTestHarness();
        var (_, publicId) = await SeedAsync(h);
        await using var db = PublicOnly(h);

        db.CurrentUserId = Guid.Empty;
        Assert.Equal([publicId], await db.Walls.Select(w => w.Id).ToListAsync());
        db.CurrentUserId = h.Owner.Id;
        Assert.Equal([publicId], await db.Walls.Select(w => w.Id).ToListAsync());
    }

    [Fact]
    public async Task AnOrdinaryAnonymousContext_IsUnchanged_AndStillSeesEveryWall()
    {
        using var h = new WallTestHarness();
        var (privateId, publicId) = await SeedAsync(h);
        await using var db = h.CreateContext();

        Assert.Equal(
            new[] { privateId, publicId }.Order(),
            (await db.Walls.Select(w => w.Id).ToListAsync()).Order());
    }

    [Fact]
    public async Task TheGrant_IsIssuedForAPublicWall_AndRefusedTheSameWayForPrivateAndMissing()
    {
        using var h = new WallTestHarness();
        var (privateId, publicId) = await SeedAsync(h);
        await using var db = PublicOnly(h);

        Assert.Equal(new WallReadGrant(WallReadGrantKind.Public, publicId), await PublicWalls.GrantAsync(db, publicId));
        Assert.Equal(WallReadGrantKind.None, (await PublicWalls.GrantAsync(db, privateId)).Kind);
        Assert.Equal(WallReadGrantKind.None, (await PublicWalls.GrantAsync(db, Guid.NewGuid())).Kind);
    }

    [Fact]
    public async Task AContextWithoutTheStamp_NeverGetsAPublicGrant()
    {
        using var h = new WallTestHarness();
        var (_, publicId) = await SeedAsync(h);
        await using var db = h.CreateContext();

        Assert.Equal(WallReadGrantKind.None, (await PublicWalls.GrantAsync(db, publicId)).Kind);
    }

    private static BlocwerkDbContext PublicOnly(WallTestHarness h) =>
        new PublicOnlyDbContextFactory(h.RootContextFactory, Blocwerk.Core.Access.PublicWallsSwitch.On).CreateDbContext();

    private static async Task<(Guid PrivateId, Guid PublicId)> SeedAsync(WallTestHarness h)
    {
        await h.SeedWallAsync(holdCount: 1);
        await using var db = h.CreateContext();
        var other = new Wall { Name = "Open", OwnerId = h.Owner.Id, IsPublic = true };
        db.Walls.Add(other);
        db.WallMembers.Add(new WallMember { WallId = other.Id, UserId = h.Owner.Id, Role = Blocwerk.Core.Enums.WallRole.Admin });
        db.Holds.AddRange(
            new Hold { WallId = other.Id, X = 0.1, Y = 0.1, Radius = 0.02 },
            new Hold { WallId = other.Id, X = 0.2, Y = 0.2, Radius = 0.02 });
        await db.SaveChangesAsync();
        return (h.WallId, other.Id);
    }
}
