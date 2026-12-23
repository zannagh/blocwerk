// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>The gyms a person climbed in: by their own climbs alone, the latest first, never a hidden or deleted one.</summary>
public sealed class GymsClimbedInTests
{
    private static readonly DateTimeOffset Noon = new(2026, 3, 10, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public async Task EachKindOfClimb_BringsItsGym_TheLatestFirst()
    {
        using var h = new WallTestHarness();
        await EachKindAsync(h);
    }

    [Fact]
    public async Task AGym_StandsOnce_ByItsLatestClimb()
    {
        using var h = new WallTestHarness();
        var sam = await GymKit.AccountAsync(h, "sam");
        var ((a, _), (b, _)) = (await GymKit.GymAsync(h, "A"), await GymKit.GymAsync(h, "B"));
        await LogAsync(h, sam, a, Noon);
        await LogAsync(h, sam, b, Noon.AddDays(1));
        await LogAsync(h, sam, a, Noon.AddDays(2));

        Assert.Equal([a, b], await ClimbedInAsync(h, sam));
    }

    [Fact]
    public async Task OnlyTheirOwnClimbsCount_NotAnothersAndNotARole()
    {
        using var h = new WallTestHarness();
        var (sam, kim) = (await GymKit.AccountAsync(h, "sam"), await GymKit.AccountAsync(h, "kim"));
        var w = await SectionKit.WorldAsync(h);
        var (other, _) = await GymKit.GymAsync(h, "Other");
        await LogAsync(h, kim, other, Noon);
        await AttemptAsync(h, kim, w.BoulderId, Noon);
        await ImportAsync(h, kim, w.GymId, Noon);
        await LogAsync(h, sam, null, Noon);

        Assert.Empty(await ClimbedInAsync(h, sam));
        Assert.Empty(await ClimbedInAsync(h, w.Owner));
        Assert.Equal(2, (await ClimbedInAsync(h, kim)).Count);
    }

    [Fact]
    public async Task AHiddenGym_IsLeftOut_AlsoForItsMaintainer_AndTakesNoPlaceOfTheLimit()
    {
        using var h = new WallTestHarness();
        var ((hidden, owner), (open, _)) = (await GymKit.GymAsync(h, "Hidden"), await GymKit.GymAsync(h, "Open"));
        await LogAsync(h, owner, open, Noon);
        await LogAsync(h, owner, hidden, Noon.AddDays(1));
        await GymKit.HideAsync(h, hidden);

        Assert.Equal([open], await ClimbedInAsync(h, owner, limit: 1));
    }

    [Fact]
    public async Task ADeletedGym_IsGone()
    {
        using var h = new WallTestHarness();
        var sam = await GymKit.AccountAsync(h, "sam");
        var ((gone, _), (stays, _)) = (await GymKit.GymAsync(h, "Gone"), await GymKit.GymAsync(h, "Stays"));
        await LogAsync(h, sam, stays, Noon);
        await LogAsync(h, sam, gone, Noon.AddDays(1));
        await GymKit.DeleteAsync(h, gone);

        Assert.Equal([stays], await ClimbedInAsync(h, sam));
    }

    [Fact]
    public async Task TheLimit_KeepsTheLatest_AndIsAtLeastOne()
    {
        using var h = new WallTestHarness();
        var sam = await GymKit.AccountAsync(h, "sam");
        var gyms = new List<Guid>();
        foreach (var day in new[] { 0, 1, 2 })
        {
            var (gymId, _) = await GymKit.GymAsync(h, $"Gym {day}");
            await LogAsync(h, sam, gymId, Noon.AddDays(day));
            gyms.Insert(0, gymId);
        }

        Assert.Equal(gyms.Take(2), await ClimbedInAsync(h, sam, limit: 2));
        Assert.Equal(gyms.Take(1), await ClimbedInAsync(h, sam, limit: 0));
    }

    [Fact]
    public async Task NobodySignedInAndASuspendedAccount_GetNone()
    {
        using var h = new WallTestHarness();
        var banned = await GymKit.AccountAsync(h, "banned");
        var (gymId, _) = await GymKit.GymAsync(h);
        await LogAsync(h, banned, gymId, Noon);
        banned.SuspendedAt = DateTimeOffset.UtcNow;

        Assert.Empty(await GymKit.ServiceAs(h, null).ClimbedInAsync(5));
        Assert.Empty(await ClimbedInAsync(h, banned));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => GymKit.ServiceAs(h, null, PublicWallsSwitch.Off).ClimbedInAsync(5));
    }

    /// <summary>A climb by grade, one on a section's boulder, one on a gym's wall the person is not on, and an imported one; also run on PostgreSQL.</summary>
    internal static async Task EachKindAsync(WallTestHarness h)
    {
        var sam = await GymKit.AccountAsync(h, "sam");
        var w = await SectionKit.WorldAsync(h);
        var ((graded, _), (walled, _), (linked, _)) = (await GymKit.GymAsync(h, "Graded"), await GymKit.GymAsync(h, "Walled"), await GymKit.GymAsync(h, "Linked"));
        await h.SeedWallAsync(holdCount: 0);
        await GymKit.PutWallIntoAsync(h, walled);
        await LogAsync(h, sam, graded, Noon);
        await AttemptAsync(h, sam, w.BoulderId, Noon.AddDays(1));
        await AttemptAsync(h, sam, await WallBoulderAsync(h), Noon.AddDays(2));
        await ImportAsync(h, sam, linked, Noon.AddDays(3));

        Assert.Equal([linked, walled, w.GymId, graded], await ClimbedInAsync(h, sam));
    }

    private static async Task<List<Guid>> ClimbedInAsync(WallTestHarness h, User who, int limit = 10) =>
        (await GymKit.ServiceAs(h, who).ClimbedInAsync(limit)).Select(g => g.Id).ToList();

    private static Task LogAsync(WallTestHarness h, User who, Guid? gymId, DateTimeOffset at) =>
        GymKit.AscentsAs(h, who).LogAsync(gymId, "6B", AttemptType.Send, at);

    private static async Task AttemptAsync(WallTestHarness h, User who, Guid boulderId, DateTimeOffset at)
    {
        await using var db = h.CreateContext();
        db.Attempts.Add(new Attempt { BoulderId = boulderId, UserId = who.Id, Type = AttemptType.Send, Timestamp = at });
        await db.SaveChangesAsync();
    }

    private static async Task<Guid> WallBoulderAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        var boulder = new Boulder { WallId = h.WallId, Name = "Board one", CreatedByUserId = h.Owner.Id };
        db.Boulders.Add(boulder);
        await db.SaveChangesAsync();
        return boulder.Id;
    }

    private static async Task ImportAsync(WallTestHarness h, User who, Guid gymId, DateTimeOffset at)
    {
        await using var db = h.CreateContext();
        var external = new ExternalGym { ExternalId = $"hall-{gymId}", Name = "Hall" };
        db.ExternalGyms.Add(external);
        db.ExternalAscents.Add(new ExternalAscent { UserId = who.Id, ExternalId = $"tick-{gymId}", ClimbName = "x", ExternalGymId = external.Id, LoggedAt = at });
        (await db.Gyms.SingleAsync(g => g.Id == gymId)).ExternalGymId = external.Id;
        await db.SaveChangesAsync();
    }
}
