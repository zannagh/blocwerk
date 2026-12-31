// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Feed;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Assets.DataDocs;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Feed;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Public;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.Public;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>
/// The way out of a gym: the wall's owner alone or an admin of its gym; the wall is a private home wall again, with its
/// members and what was logged, and the gym's people have no rights on it.
/// </summary>
public sealed class GymWallOutTests
{
    [Theory]
    [InlineData(true, false)]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(false, true)]
    public async Task TheOwnerOrTheGymsAdmin_TakesTheWallOut_AndItIsAPrivateHomeWallAgain(bool byOwner, bool flaggedPublic)
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var member = await h.AddMemberAsync("member@test", WallRole.Member);
        var (admin, moderator) = (await GymKit.AccountAsync(h, "admin"), await GymKit.AccountAsync(h, "mod"));
        var (gymId, _) = await GymKit.GymAsync(h, "Blockhaus", (admin, GymRole.Admin), (moderator, GymRole.Moderator));
        await PublicReadKit.FlagAsync(h, h.WallId, flaggedPublic);
        await GymKit.PutWallIntoAsync(h, gymId);
        Assert.Equal(WallReadGrantKind.Public, await PublicWallKit.GrantAsync(h, PublicWallsSwitch.On));
        var who = byOwner ? h.Owner : admin;
        Assert.Equal(new GymWallState(gymId, "Blockhaus", byOwner), await ServiceAs(h, who).StateAsync(h.WallId));
        var membersBefore = await MembersAsync(h);
        var visitor = await GymKit.AccountAsync(h, "visitor");
        await using (var homes = h.CreateContext())
        {
            await homes.Users.IgnoreQueryFilters().ExecuteUpdateAsync(s => s.SetProperty(u => u.HomeWallId, (Guid?)h.WallId));
        }

        await ServiceAs(h, who).TakeOutAsync(h.WallId);

        // It stays the home of those who can still open it, and of nobody else: not a visitor's, not the gym's people's.
        await using (var homes = h.CreateContext())
        {
            var kept = await homes.Users.IgnoreQueryFilters().Where(u => u.HomeWallId == h.WallId).Select(u => u.Id).ToListAsync();
            Assert.Equal(new[] { h.Owner.Id, member.Id }.Order(), kept.Order());
            Assert.True(await homes.Users.IgnoreQueryFilters().AnyAsync(u => u.Id == visitor.Id && u.HomeWallId == null));
        }

        Assert.Equal(WallReadGrantKind.None, await PublicWallKit.GrantAsync(h, PublicWallsSwitch.On));
        Assert.Null(await ServiceAs(h, who).StateAsync(h.WallId));
        Assert.Equal(membersBefore, await MembersAsync(h));
        foreach (var (person, sees) in new[] { (h.Owner, true), (member, true), (admin, false), (moderator, false) })
        {
            await using var db = h.CreateContext();
            db.CurrentUserId = person.Id;
            Assert.Equal(sees, await db.Walls.AnyAsync(w => w.Id == h.WallId));
        }

        await using var read = h.CreateContext();
        var entry = Assert.Single(await read.ActivityLog.IgnoreQueryFilters().Where(a => a.Type == ActivityType.WallMadePrivate).ToListAsync());
        Assert.Equal((h.WallId, who.Id), (entry.WallId, entry.UserId));
        await ServiceAs(h, h.Owner).TakeOutAsync(h.WallId);
        await AssertOneLogEntryAsync(h, gymId, who);
        Assert.Equal(1, await read.ActivityLog.IgnoreQueryFilters().CountAsync(a => a.Type == ActivityType.WallMadePrivate));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WhoAddedAWall_KeepsIt_AndTakesItOut_AfterTheirRoleInTheGymEnded(bool removed)
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var (gymId, gymOwner) = await GymKit.GymAsync(h, "Blockhaus", (h.Owner, GymRole.Moderator));
        await GymKit.PutWallIntoAsync(h, gymId);

        await GymKit.ServiceAs(h, removed ? gymOwner : h.Owner).RemoveMemberAsync(gymId, h.Owner.Id);

        Assert.DoesNotContain(h.Owner.Id, (await GymKit.RolesAsync(h, gymId)).Select(r => r.UserId));
        Assert.Equal(new GymWallState(gymId, "Blockhaus", true), await ServiceAs(h, h.Owner).StateAsync(h.WallId));
        await ServiceAs(h, h.Owner).TakeOutAsync(h.WallId);
        await using var db = h.CreateContext();
        var wall = await db.Walls.IgnoreQueryFilters().SingleAsync(w => w.Id == h.WallId);
        Assert.Equal((h.Owner.Id, (Guid?)null), (wall.OwnerId, wall.GymId));
    }

    [Fact]
    public async Task NobodyElse_TakesItOut_NorReadsTheSetting()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var wallAdmin = await h.AddMemberAsync("wall-admin@test", WallRole.Admin);
        var (moderator, stranger) = (await GymKit.AccountAsync(h, "mod"), await GymKit.AccountAsync(h, "stranger"));
        var suspended = await GymKit.AccountAsync(h, "suspended", suspended: true);
        var (gymId, gymOwner) = await GymKit.GymAsync(h, "Blockhaus", (moderator, GymRole.Moderator), (suspended, GymRole.Admin));
        var (_, otherAdmin) = await GymKit.GymAsync(h, "Other");
        await GymKit.PutWallIntoAsync(h, gymId);

        foreach (var who in new[] { wallAdmin, moderator, stranger, suspended, otherAdmin })
        {
            Assert.Null(await ServiceAs(h, who).StateAsync(h.WallId));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => ServiceAs(h, who).TakeOutAsync(h.WallId));
        }

        var kiosk = Substitute.For<IKioskContext>();
        kiosk.IsKiosk.Returns(true);
        Assert.Null(await ServiceAs(h, h.Owner, kiosk: kiosk).StateAsync(h.WallId));
        await Assert.ThrowsAsync<KioskRestrictedException>(() => ServiceAs(h, h.Owner, kiosk: kiosk).TakeOutAsync(h.WallId));
        await using var db = h.CreateContext();
        Assert.Equal(gymId, await db.Walls.IgnoreQueryFilters().Where(w => w.Id == h.WallId).Select(w => w.GymId).SingleAsync());

        // On a home wall there is nothing to take out, for its owner either; a gym's admin has no say on it.
        await GymKit.PutWallIntoAsync(h, null);
        Assert.Null(await ServiceAs(h, h.Owner).StateAsync(h.WallId));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => ServiceAs(h, gymOwner).TakeOutAsync(h.WallId));
    }

    [Fact]
    public async Task OutOfAHiddenGymToo_EveryViewerDecidesAgain_AndTheGymsPeopleHoldNoLinkAndNoKeyOfIt()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var admin = await GymKit.AccountAsync(h, "admin");
        var (gymId, _) = await GymKit.GymAsync(h, "Blockhaus", (admin, GymRole.Admin));
        await GymKit.PutWallIntoAsync(h, gymId);
        await GymKit.HideAsync(h, gymId);
        await using (var db = h.CreateContext())
        {
            db.ApiKeys.Add(new ApiKey { Name = "Admin's tablet", Scope = ApiKeyScope.Kiosk, UserId = admin.Id, WallId = h.WallId, KeyHash = "hash", Prefix = "abc" });
            await db.Walls.IgnoreQueryFilters().Where(w => w.Id == h.WallId).ExecuteUpdateAsync(s => s.SetProperty(w => w.JoinToken, "known"));
            await db.SaveChangesAsync();
        }

        var (store, epoch) = (new DataDocumentStore(), Guid.NewGuid());
        store.Publish(PublicDocument(h.WallId, epoch), epoch);
        var before = await UpdatesAsync(h);

        await ServiceAs(h, h.Owner, store).TakeOutAsync(h.WallId);

        Assert.Equal(before + 1, await UpdatesAsync(h));
        Assert.Null(store.Current(h.WallId, DocumentAudience.Public, "wall"));
        await using var read = h.CreateContext();
        var wall = await read.Walls.IgnoreQueryFilters().SingleAsync(w => w.Id == h.WallId);
        Assert.Null(wall.GymId);
        Assert.NotEqual("known", wall.JoinToken);
        var key = await read.ApiKeys.IgnoreQueryFilters().SingleAsync();
        Assert.Equal((h.Owner.Id, "Kiosk key abc"), (key.UserId, key.Name));

        // The gym's own log has it also when the gym is hidden.
        await AssertOneLogEntryAsync(h, gymId, h.Owner);

        // It was not public in the hidden gym, so nothing says it was made private now.
        Assert.False(await read.ActivityLog.IgnoreQueryFilters().AnyAsync(a => a.Type == ActivityType.WallMadePrivate));
    }

    internal static GymWallService ServiceAs(WallTestHarness h, User who, DataDocumentStore? documents = null, IKioskContext? kiosk = null, WallCreationOptions? options = null)
    {
        var current = Substitute.For<ICurrentUserService>();
        current.GetCurrentUserAsync().Returns(who);
        return new GymWallService(h.DbContextFactory, current, documents ?? new DataDocumentStore(), NullLogger<GymWallService>.Instance, kiosk, options);
    }

    private static async Task AssertOneLogEntryAsync(WallTestHarness h, Guid gymId, User who)
    {
        await using var db = h.CreateContext();
        var entry = Assert.Single(await db.GymLog.Where(e => e.GymId == gymId).ToListAsync());
        Assert.Equal((GymLogType.WallTakenOut, who.Id, (Guid?)null, $"wall {h.WallId}"), (entry.Type, entry.ActorId, entry.SubjectUserId, entry.Details));
    }

    private static async Task<int> UpdatesAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        return await db.WallChanges.CountAsync(c => c.WallId == h.WallId && c.Kind == FeedKinds.WallUpdated);
    }

    private static async Task<List<(Guid UserId, WallRole Role)>> MembersAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        return (await db.WallMembers.IgnoreQueryFilters().Where(m => m.WallId == h.WallId).OrderBy(m => m.UserId).ToListAsync())
            .Select(m => (m.UserId, m.Role)).ToList();
    }

    private static StoredDataDocument PublicDocument(Guid wallId, Guid epoch)
    {
        var mark = new FeedCursor(epoch, new FeedPosition(null, 1));
        return new StoredDataDocument(wallId, DocumentAudience.Public, "wall", "aa", [1], [1], mark, mark, [], []);
    }
}
