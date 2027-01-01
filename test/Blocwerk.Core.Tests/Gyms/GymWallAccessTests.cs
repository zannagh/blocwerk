// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Feed;
using Blocwerk.Core.Public;
using Blocwerk.Core.Public.AccessRequests;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.Public;
using Blocwerk.Web.Controllers;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>
/// The rule for a gym's walls, in both directions: a role in the gym is the same role on its walls, a role on a wall is
/// nothing in a gym, a gym's wall is public without its flag and cannot go private, and a home wall is as it was.
/// </summary>
public sealed class GymWallAccessTests
{
    [Fact]
    public async Task AGymRole_IsTheSameRoleOnTheGymsWall() => await GymRolesReachTheWallAsync(new WallTestHarness());

    [Fact]
    public async Task AGymsWall_IsPublicWithoutItsFlag() => await GymWallIsPublicAsync(new WallTestHarness());

    [Fact]
    public async Task ARoleOnAHomeWall_GivesNothingInAGym_AndAGymRoleNothingOnAHomeWall()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var wallAdmin = await h.AddMemberAsync("walladmin@test", WallRole.Admin);
        var gymAdmin = await GymKit.AccountAsync(h, "gymadmin");
        var (gymId, _) = await GymKit.GymAsync(h, "Blockhaus", (gymAdmin, GymRole.Admin));

        // The wall admin (and the wall's owner) in the gym: a stranger.
        foreach (var who in new[] { wallAdmin, h.Owner })
        {
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => GymKit.ServiceAs(h, who).UpdateAsync(gymId, GymKit.Draft));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => GymKit.ServiceAs(h, who).SetMemberAsync(gymId, who.Id, GymRole.Admin));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => GymKit.ServiceAs(h, who).MembersAsync(gymId));
            Assert.Null((await GymKit.ServiceAs(h, who).GetAsync(gymId))!.MyRole);
        }

        // The gym admin on the home wall: nothing, and the wall is not public.
        Assert.Equal((false, false, false, null), await StandingAsync(h, gymAdmin.Id));
        Assert.Equal(WallReadGrantKind.None, await PublicWallKit.GrantAsync(h, PublicWallsSwitch.On));

        // Once the wall is in ANOTHER gym, this gym's admin still holds nothing on it.
        var (otherGym, _) = await GymKit.GymAsync(h, "Boulderwelt");
        await GymKit.PutWallIntoAsync(h, otherGym);
        Assert.Equal((false, false, false, null), await StandingAsync(h, gymAdmin.Id));
    }

    [Fact]
    public async Task AGymsWall_CannotGoPrivate_AndAHomeWallStillCan()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var (gymId, _) = await GymKit.GymAsync(h);
        await PublicReadKit.FlagAsync(h, h.WallId, true);
        await GymKit.PutWallIntoAsync(h, gymId);

        var refused = await Assert.ThrowsAsync<UserFacingException>(() => PublicWallKit.Service(h).MakePrivateAsync(h.WallId));
        Assert.Equal(PublicWallService.GymWallRefusal, refused.Message);
        Assert.Equal(PublicWallState.Hidden, await PublicWallKit.Service(h).StateAsync(h.WallId));
        Assert.Equal(WallReadGrantKind.Public, await PublicWallKit.GrantAsync(h, PublicWallsSwitch.On));

        await GymKit.PutWallIntoAsync(h, null);
        Assert.True(await PublicWallKit.Service(h).MakePrivateAsync(h.WallId));
        Assert.Equal(WallReadGrantKind.None, await PublicWallKit.GrantAsync(h, PublicWallsSwitch.On));
    }

    [Fact]
    public async Task AHiddenGymsWall_IsReadNowhere_NotThroughThePublicSets_AndNotPastTheFilters()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 2);
        var (gymId, _) = await GymKit.GymAsync(h);
        await GymKit.PutWallIntoAsync(h, gymId);
        var stranger = await AccessRequestKit.StrangerAsync(h, "asker");
        Assert.Equal(AccessRequestPhase.Pending, (await AccessRequestKit.ServiceAs(h, stranger).RequestAsync(h.WallId, null, null, showsAccount: true)).Phase);

        await GymKit.ServiceAs(h, await GymKit.AccountAsync(h, "root", appAdmin: true)).SetHiddenAsync(gymId, true);

        // What a visitor's documents are built from: the sets of a public-only context.
        await using (var visitor = new Blocwerk.Core.Data.PublicOnlyDbContextFactory(h.RootContextFactory, PublicWallsSwitch.On).CreateDbContext())
        {
            Assert.Equal(0, await visitor.Holds.CountAsync());
            Assert.Equal(0, await visitor.Walls.CountAsync());
        }

        // A reader past the filters, with OnlyPublic as its one gate: asking to join.
        var other = await AccessRequestKit.StrangerAsync(h, "other");
        await Assert.ThrowsAsync<Blocwerk.Core.Public.AccessRequests.AccessRequestsUnavailableException>(
            () => AccessRequestKit.ServiceAs(h, other).RequestAsync(h.WallId, null, null, showsAccount: true));
    }

    // A hidden gym is closed to a visitor twice: by the gym's own filter and by each set's predicate. Reading cannot
    // tell the two apart, so the predicate is checked where it is written: each set of a wall names the hidden gym.
    [Fact]
    public void EveryPublicSetOfAWall_ExcludesAHiddenGym_InItsOwnPredicate()
    {
        using var h = new WallTestHarness();
        using var db = h.CreateContext();

        var silent = Blocwerk.Core.Data.BlocwerkDbContext.PublicReadableSets
            .Where(t => t != typeof(Entities.Gym) && t != typeof(Entities.Wall))
            .Where(t => !db.Model.FindEntityType(t)!.GetDeclaredQueryFilters()
                .Single(f => f.Key == Blocwerk.Core.Data.BlocwerkDbContext.PublicOnlyFilter).Expression!.ToString().Contains("Gym.IsHidden"))
            .Select(t => t.Name)
            .ToList();

        Assert.Empty(silent);
    }

    /// <summary>A gym admin, a gym moderator and a stranger on the gym's wall; also run on PostgreSQL.</summary>
    internal static async Task GymRolesReachTheWallAsync(WallTestHarness harness)
    {
        using var h = harness;
        await h.SeedWallAsync(holdCount: 0);
        var (admin, moderator, stranger) = (await GymKit.AccountAsync(h, "gymadmin"), await GymKit.AccountAsync(h, "gymmod"), await GymKit.AccountAsync(h, "stranger"));
        var (gymId, _) = await GymKit.GymAsync(h, "Blockhaus", (admin, GymRole.Admin), (moderator, GymRole.Moderator));
        Assert.Equal((false, false, false, null), await StandingAsync(h, admin.Id));

        await GymKit.PutWallIntoAsync(h, gymId);

        Assert.Equal((true, true, true, "Admin"), await StandingAsync(h, admin.Id));
        Assert.Equal((true, false, true, "Moderator"), await StandingAsync(h, moderator.Id));
        Assert.Equal((false, false, false, null), await StandingAsync(h, stranger.Id));
        await using var db = h.CreateContext();
        Assert.True((await FeedViewers.ForUserAsync(db, h.WallId, admin.Id))!.SameAs(FeedViewer.Setter(admin.Id)));
        Assert.True((await FeedViewers.ForUserAsync(db, h.WallId, moderator.Id))!.SameAs(FeedViewer.Setter(moderator.Id)));
        Assert.Null(await FeedViewers.ForUserAsync(db, h.WallId, stranger.Id));

        // The wall's own member keeps the higher of the two roles.
        var both = await h.AddMemberAsync("both@test", WallRole.Admin);
        await GymKit.JoinAsync(h, admin, gymId, both, GymRole.Moderator);
        Assert.Equal((true, true, true, "Admin"), await StandingAsync(h, both.Id));
        Assert.Equal(["Blockhaus"], (await GymKit.ServiceAs(h, stranger).SearchAsync("block", "FREIBURG")).Select(g => g.Name));
    }

    /// <summary>The gym's wall on a public-only context: public with the switch on, unless the gym is hidden; also run on PostgreSQL.</summary>
    internal static async Task GymWallIsPublicAsync(WallTestHarness harness)
    {
        using var h = harness;
        await h.SeedWallAsync(holdCount: 2);
        var (gymId, _) = await GymKit.GymAsync(h);
        Assert.Equal(WallReadGrantKind.None, await PublicWallKit.GrantAsync(h, PublicWallsSwitch.On));

        await GymKit.PutWallIntoAsync(h, gymId);

        Assert.Equal(WallReadGrantKind.Public, await PublicWallKit.GrantAsync(h, PublicWallsSwitch.On));
        Assert.Equal(WallReadGrantKind.None, await PublicWallKit.GrantAsync(h, PublicWallsSwitch.Off));
        await using (var visitor = new Blocwerk.Core.Data.PublicOnlyDbContextFactory(h.RootContextFactory, PublicWallsSwitch.On).CreateDbContext())
        {
            Assert.Equal(2, await visitor.Holds.CountAsync());
            Assert.Empty(await visitor.GymMembers.ToListAsync());
        }

        await PublicReadKit.UpdateModeAsync(h, h.WallId, true);
        Assert.Equal(WallReadGrantKind.None, await PublicWallKit.GrantAsync(h, PublicWallsSwitch.On));
        await PublicReadKit.UpdateModeAsync(h, h.WallId, false);
        await GymKit.ServiceAs(h, await GymKit.AccountAsync(h, "root", appAdmin: true)).SetHiddenAsync(gymId, true);
        Assert.Equal(WallReadGrantKind.None, await PublicWallKit.GrantAsync(h, PublicWallsSwitch.On));
    }

    // Whether the wall filter lets them in, the two guards, and the role the device routes act by.
    private static async Task<(bool Sees, bool Admin, bool Editor, string? Role)> StandingAsync(WallTestHarness h, Guid userId)
    {
        await using var db = h.CreateContext();
        db.CurrentUserId = userId;
        var user = await db.Users.SingleAsync(u => u.Id == userId);
        var previous = h.ActingUser;
        h.ActingUser = user;
        var caller = await WallCaller.ReadAsync(h.DbContextFactory, h.CurrentUser, h.WallId, default);
        h.ActingUser = previous;
        return (
            await db.Walls.AnyAsync(x => x.Id == h.WallId),
            await WallAdminGuard.IsWallAdminAsync(db, h.WallId, userId, default),
            await WallAdminGuard.IsWallModeratorOrAboveAsync(db, h.WallId, userId, default),
            caller is { IsMember: true } ? caller.RoleName : null);
    }
}
