// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Feed;
using Blocwerk.Core.Access;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.Public;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>A person's gyms and gym roles when their account is erased or merged into another.</summary>
public sealed class GymAccountTests
{
    [Fact]
    public async Task ErasingTheOwner_HandsTheGymToItsOldestOtherAdmin_AndItStaysListed()
    {
        using var h = new WallTestHarness();
        var (admin, moderator, reader) = (await GymKit.AccountAsync(h, "admin"), await GymKit.AccountAsync(h, "mod"), await GymKit.AccountAsync(h, "reader"));
        var suspended = await GymKit.AccountAsync(h, "suspended", suspended: true);
        var (gymId, owner) = await GymKit.GymAsync(
            h, "Blockhaus", (suspended, GymRole.Admin), (moderator, GymRole.Moderator), (admin, GymRole.Admin));

        await EraseAsync(h, owner.Id);

        await using var db = h.CreateContext();
        var gym = await db.Gyms.SingleAsync(g => g.Id == gymId);
        Assert.Equal((admin.Id, false), (gym.OwnerId, gym.IsHidden));
        Assert.Equal([(suspended.Id, GymRole.Admin), (moderator.Id, GymRole.Moderator), (admin.Id, GymRole.Admin)], await GymKit.RolesAsync(h, gymId));
        Assert.Single(await GymKit.ServiceAs(h, reader).SearchAsync("block", null));
        Assert.Empty(await db.GymLog.ToListAsync());
    }

    [Fact]
    public async Task ErasingTheOnlyAdmin_HidesTheGym_SoItsNameAndAddressLeaveListAndSearch_AndItsWallsClose()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var (moderator, reader) = (await GymKit.AccountAsync(h, "mod"), await GymKit.AccountAsync(h, "reader"));
        var (gymId, owner) = await GymKit.GymAsync(h, "Annas Garage", (moderator, GymRole.Moderator));
        await GymKit.PutWallIntoAsync(h, gymId);
        Assert.Equal(WallReadGrantKind.Public, await PublicWallKit.GrantAsync(h, PublicWallsSwitch.On));

        await EraseAsync(h, owner.Id);

        await using var db = h.CreateContext();
        var gym = await db.Gyms.SingleAsync(g => g.Id == gymId);
        Assert.Equal((owner.Id, true), (gym.OwnerId, gym.IsHidden));
        Assert.Equal([(moderator.Id, GymRole.Moderator)], await GymKit.RolesAsync(h, gymId));
        Assert.Empty(await GymKit.ServiceAs(h, reader).SearchAsync("anna", null));
        Assert.Empty((await GymKit.ServiceAs(h, reader).ListAsync(0, 20)).Gyms);
        Assert.Null(await GymKit.ServiceAs(h, reader).GetAsync(gymId));
        Assert.Equal(WallReadGrantKind.None, await PublicWallKit.GrantAsync(h, PublicWallsSwitch.On));
        var entry = Assert.Single(await db.GymLog.ToListAsync());
        Assert.Equal((GymLogType.Hidden, GhostUser.Id), (entry.Type, entry.ActorId));
        Assert.Contains(await db.WallChanges.ToListAsync(), c => c.WallId == h.WallId && c.Kind == FeedKinds.WallUpdated);
    }

    [Fact]
    public async Task AMerge_MovesGymsAndRolesToTheTarget_TheHigherRoleStays_AndNoGymIsLeftWithoutAnAdmin()
    {
        using var h = new WallTestHarness();
        var (source, target) = (await GymKit.AccountAsync(h, "source"), await GymKit.AccountAsync(h, "target"));
        var (targetIsAdmin, _) = await GymKit.GymAsync(h, "A", (source, GymRole.Moderator), (target, GymRole.Admin));
        var (sourceIsAdmin, _) = await GymKit.GymAsync(h, "B", (source, GymRole.Admin), (target, GymRole.Moderator));
        var (sourceOnly, other) = await GymKit.GymAsync(h, "C", (source, GymRole.Moderator));
        var owned = await OwnedByAsync(h, "D", source.Id, withRow: true);
        var ownedWithoutRow = await OwnedByAsync(h, "E", source.Id, withRow: false);
        var ownedTargetModerates = await OwnedByAsync(h, "F", source.Id, withRow: true, (target.Id, GymRole.Moderator));

        await using (var write = h.CreateContext())
        {
            write.GymLog.Add(new Entities.GymLogEntry { GymId = sourceOnly, ActorId = other.Id, SubjectUserId = source.Id, Type = GymLogType.MemberSet });
            write.GymLog.Add(new Entities.GymLogEntry { GymId = owned, ActorId = source.Id, SubjectUserId = other.Id, Type = GymLogType.MemberSet });
            await write.SaveChangesAsync();
        }

        await new AccountMergeService(h.DbContextFactory, NullLogger<AccountMergeService>.Instance).MergeUsersAsync(source.Id, target.Id);

        await using var db = h.CreateContext();
        Assert.Equal((other.Id, target.Id), await db.GymLog.Where(e => e.GymId == sourceOnly).Select(e => new ValueTuple<Guid, Guid?>(e.ActorId, e.SubjectUserId)).SingleAsync());
        Assert.Equal((target.Id, other.Id), await db.GymLog.Where(e => e.GymId == owned).Select(e => new ValueTuple<Guid, Guid?>(e.ActorId, e.SubjectUserId)).SingleAsync());
        Assert.False(await db.GymMembers.AnyAsync(m => m.UserId == source.Id));
        Assert.False(await db.Gyms.AnyAsync(g => g.OwnerId == source.Id || g.IsHidden));
        var roles = await db.GymMembers.Where(m => m.UserId == target.Id).ToDictionaryAsync(m => m.GymId, m => m.Role);
        Assert.Equal(GymRole.Admin, roles[targetIsAdmin]);
        Assert.Equal(GymRole.Admin, roles[sourceIsAdmin]);
        Assert.Equal(GymRole.Moderator, roles[sourceOnly]);
        Assert.Equal(other.Id, (await db.Gyms.SingleAsync(g => g.Id == sourceOnly)).OwnerId);
        foreach (var gymId in new[] { owned, ownedWithoutRow, ownedTargetModerates })
        {
            Assert.Equal(target.Id, (await db.Gyms.SingleAsync(g => g.Id == gymId)).OwnerId);
            Assert.Equal(GymRole.Admin, roles[gymId]);
        }
    }

    [Fact]
    public async Task ClimbsLoggedByGrade_GoWithAnErasedAccount_AndMoveWithAMergedOne()
    {
        using var h = new WallTestHarness();
        var (leaver, source, target) = (await GymKit.AccountAsync(h, "leaver"), await GymKit.AccountAsync(h, "source"), await GymKit.AccountAsync(h, "target"));
        var (gymId, _) = await GymKit.GymAsync(h);
        await GymKit.AscentsAs(h, leaver).LogAsync(gymId, "6A", AttemptType.Send);
        var moved = await GymKit.AscentsAs(h, source).LogAsync(gymId, "6B", AttemptType.Flash);
        var kept = await GymKit.AscentsAs(h, target).LogAsync(gymId, "6C", AttemptType.Send);

        await EraseAsync(h, leaver.Id);
        await new AccountMergeService(h.DbContextFactory, NullLogger<AccountMergeService>.Instance).MergeUsersAsync(source.Id, target.Id);

        await using var db = h.CreateContext();
        var left = await db.GymAscents.OrderBy(a => a.Grade).ToListAsync();
        Assert.Equal([(moved.Id, target.Id), (kept.Id, target.Id)], left.Select(a => (a.Id, a.UserId)));
        Assert.Equal(2, (await GymKit.AscentsAs(h, target).ListMineAsync(gymId, 0, 20)).Ascents.Count);
    }

    private static async Task EraseAsync(WallTestHarness h, Guid userId)
    {
        await using (var db = h.CreateContext())
        {
            h.ActingUser = await db.Users.SingleAsync(u => u.Id == userId);
        }

        Assert.True(await DeletionFixture.CreateService(h, h.BetaStorage).DeleteAsync(userId));
    }

    private static async Task<Guid> OwnedByAsync(WallTestHarness h, string name, Guid ownerId, bool withRow, params (Guid UserId, GymRole Role)[] others)
    {
        await using var db = h.CreateContext();
        var gym = new Entities.Gym { Name = name, Address = "Musterstr. 1, Freiburg", OwnerId = ownerId };
        db.Gyms.Add(gym);
        if (withRow)
        {
            db.GymMembers.Add(new Entities.GymMember { GymId = gym.Id, UserId = ownerId, Role = GymRole.Admin });
        }

        db.GymMembers.AddRange(others.Select(o => new Entities.GymMember { GymId = gym.Id, UserId = o.UserId, Role = o.Role }));
        await db.SaveChangesAsync();
        return gym.Id;
    }
}
