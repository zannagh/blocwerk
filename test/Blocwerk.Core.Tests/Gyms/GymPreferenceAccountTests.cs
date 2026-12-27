// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>Starred gyms and remembered map filters when an account is erased or merged, and when a gym is deleted.</summary>
public sealed class GymPreferenceAccountTests
{
    [Fact]
    public async Task ErasingTheAccount_RemovesItsStarsAndFilters_AndOnlyThose()
    {
        using var h = new WallTestHarness();
        var (leaver, stayer) = (await GymKit.AccountAsync(h, "leaver"), await GymKit.AccountAsync(h, "stayer"));
        var (gymId, _) = await GymKit.GymAsync(h);
        await SeedAsync(h, leaver, gymId, "red");
        await SeedAsync(h, stayer, gymId, "blue");

        await using (var db = h.CreateContext())
        {
            h.ActingUser = await db.Users.SingleAsync(u => u.Id == leaver.Id);
        }

        Assert.True(await DeletionFixture.CreateService(h, h.BetaStorage).DeleteAsync(leaver.Id));

        await using var after = h.CreateContext();
        Assert.Equal([stayer.Id], await after.GymFavourites.Select(f => f.UserId).ToListAsync());
        Assert.Equal([stayer.Id], await after.GymMapFilterMemories.Select(m => m.UserId).ToListAsync());
    }

    [Fact]
    public async Task DeletingAGym_RemovesEveryonesStarsAndFiltersOnIt_AndNoOtherGyms()
    {
        using var h = new WallTestHarness();
        var (one, two) = (await GymKit.AccountAsync(h, "one"), await GymKit.AccountAsync(h, "two"));
        var (gone, _) = await GymKit.GymAsync(h, "Gone");
        var (kept, _) = await GymKit.GymAsync(h, "Kept");
        foreach (var person in new[] { one, two })
        {
            await SeedAsync(h, person, gone, "red");
            await SeedAsync(h, person, kept, "red");
        }

        await GymKit.DeleteAsync(h, gone);

        await using var db = h.CreateContext();
        Assert.Equal([kept, kept], await db.GymFavourites.Select(f => f.GymId).ToListAsync());
        Assert.Equal([kept, kept], await db.GymMapFilterMemories.Select(m => m.GymId).ToListAsync());
    }

    [Fact]
    public async Task AMerge_KeepsBothAccountsStars_OneRowWithTheEarlierTimeWhereBothStarred()
    {
        using var h = new WallTestHarness();
        var (source, target) = (await GymKit.AccountAsync(h, "source"), await GymKit.AccountAsync(h, "target"));
        var (both, onlySource, onlyTarget) = (await Gym(h, "Both"), await Gym(h, "Only source"), await Gym(h, "Only target"));
        var early = DateTimeOffset.UtcNow.AddDays(-10);
        var late = DateTimeOffset.UtcNow.AddDays(-2);
        await StarAsync(h, source, both, early);
        await StarAsync(h, source, onlySource, late);
        await StarAsync(h, target, both, late);
        await StarAsync(h, target, onlyTarget, late);

        await MergeAsync(h, source, target);

        await using var db = h.CreateContext();
        var rows = await db.GymFavourites.ToListAsync();
        Assert.Equal(3, rows.Count);
        Assert.All(rows, r => Assert.Equal(target.Id, r.UserId));
        Assert.Equal(early, rows.Single(r => r.GymId == both).CreatedAt);
        Assert.True(new HashSet<Guid> { both, onlySource, onlyTarget }.SetEquals(rows.Select(r => r.GymId)));
    }

    [Fact]
    public async Task AMerge_KeepsTheTargetsFilter_AndMovesTheSourcesOnlyToGymsWhereTheTargetHasNone()
    {
        using var h = new WallTestHarness();
        var (source, target) = (await GymKit.AccountAsync(h, "source"), await GymKit.AccountAsync(h, "target"));
        var (both, onlySource) = (await Gym(h, "Both"), await Gym(h, "Only source"));
        await FilterAsync(h, source, both, "red");
        await FilterAsync(h, source, onlySource, "pink");
        await FilterAsync(h, target, both, "blue");

        await MergeAsync(h, source, target);

        await using var db = h.CreateContext();
        var rows = await db.GymMapFilterMemories.OrderBy(m => m.Colors).ToListAsync();
        Assert.Equal([("blue", both, target.Id), ("pink", onlySource, target.Id)], rows.Select(r => (r.Colors, r.GymId, r.UserId)));
    }

    private static async Task<Guid> Gym(WallTestHarness h, string name) => (await GymKit.GymAsync(h, name)).GymId;

    private static async Task SeedAsync(WallTestHarness h, User who, Guid gymId, string color)
    {
        await GymPreferenceTests.As(h, who).SetFavouriteAsync(gymId, true);
        await GymPreferenceTests.As(h, who).SaveFilterAsync(gymId, new GymFilterMemory([color], null, null, null));
    }

    private static async Task StarAsync(WallTestHarness h, User who, Guid gymId, DateTimeOffset at)
    {
        await using var db = h.CreateContext();
        db.GymFavourites.Add(new GymFavourite { UserId = who.Id, GymId = gymId, CreatedAt = at });
        await db.SaveChangesAsync();
    }

    private static async Task FilterAsync(WallTestHarness h, User who, Guid gymId, string color)
    {
        await using var db = h.CreateContext();
        db.GymMapFilterMemories.Add(new GymMapFilterMemory { UserId = who.Id, GymId = gymId, Colors = color });
        await db.SaveChangesAsync();
    }

    private static Task MergeAsync(WallTestHarness h, User source, User target) =>
        new AccountMergeService(h.DbContextFactory, NullLogger<AccountMergeService>.Instance).MergeUsersAsync(source.Id, target.Id);
}
