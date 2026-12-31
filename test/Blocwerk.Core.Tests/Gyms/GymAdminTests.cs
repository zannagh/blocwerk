// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>What only app admins do to a gym: hand it over (with its audit entry), hide it and delete it.</summary>
public sealed class GymAdminTests
{
    [Fact]
    public async Task AnAppAdmin_HandsAGymOver_WithAnAuditEntry_AndTheFormerOwnerStaysARemovableAdmin()
    {
        using var h = new WallTestHarness();
        var (root, official) = (await GymKit.AccountAsync(h, "root", appAdmin: true), await GymKit.AccountAsync(h, "official"));
        var (gymId, former) = await GymKit.GymAsync(h);

        await GymKit.ServiceAs(h, root).HandOverAsync(gymId, official.Id);

        Assert.True((await GymKit.ServiceAs(h, official).GetAsync(gymId))!.IsOwner);
        Assert.Equal([(former.Id, GymRole.Admin), (official.Id, GymRole.Admin)], await GymKit.RolesAsync(h, gymId));
        var entry = Assert.Single(await LogAsync(h, gymId));
        Assert.Equal((GymLogType.HandedOver, root.Id, official.Id, $"from {former.Id}"), (entry.Type, entry.ActorId, entry.SubjectUserId, entry.Details));
        await GymKit.ServiceAs(h, official).RemoveMemberAsync(gymId, former.Id);
        Assert.Equal([(official.Id, GymRole.Admin)], await GymKit.RolesAsync(h, gymId));
    }

    [Fact]
    public async Task NobodyButAnAppAdmin_HandsOver_Hides_OrDeletes_NotEvenTheOwner()
    {
        using var h = new WallTestHarness();
        var (stranger, suspendedRoot) = (await GymKit.AccountAsync(h, "stranger"), await GymKit.AccountAsync(h, "root", appAdmin: true, suspended: true));
        var (gymId, owner) = await GymKit.GymAsync(h);

        foreach (var who in new User?[] { owner, stranger, suspendedRoot, null })
        {
            var service = GymKit.ServiceAs(h, who);
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.HandOverAsync(gymId, stranger.Id));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.SetHiddenAsync(gymId, true));
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.DeleteAsync(gymId, "Blockhaus"));
        }

        Assert.Empty(await LogAsync(h, gymId));
        Assert.Equal([(owner.Id, GymRole.Admin)], await GymKit.RolesAsync(h, gymId));
    }

    [Fact]
    public async Task AHandover_ToAnAccountThatIsGoneOrSuspended_IsRefused()
    {
        using var h = new WallTestHarness();
        var (root, suspended) = (await GymKit.AccountAsync(h, "root", appAdmin: true), await GymKit.AccountAsync(h, "suspended", suspended: true));
        var (gymId, _) = await GymKit.GymAsync(h);

        await Assert.ThrowsAsync<InvalidOperationException>(() => GymKit.ServiceAs(h, root).HandOverAsync(gymId, suspended.Id));
        await Assert.ThrowsAsync<InvalidOperationException>(() => GymKit.ServiceAs(h, root).HandOverAsync(gymId, Guid.NewGuid()));
        Assert.Empty(await LogAsync(h, gymId));
    }

    [Fact]
    public async Task Hiding_IsLogged_AndDeletingAGym_LeavesItsWallAsAHomeWall()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var root = GymKit.ServiceAs(h, await GymKit.AccountAsync(h, "root", appAdmin: true));
        var (gymId, _) = await GymKit.GymAsync(h);
        await GymKit.PutWallIntoAsync(h, gymId);

        await root.SetHiddenAsync(gymId, true);
        await root.SetHiddenAsync(gymId, true);
        await root.SetHiddenAsync(gymId, false);
        Assert.Equal([GymLogType.Hidden, GymLogType.Shown], (await LogAsync(h, gymId)).Select(e => e.Type));

        await root.SetHiddenAsync(gymId, true);
        await root.DeleteAsync(gymId, "Blockhaus");

        // The log outlives the gym and keeps its name.
        var last = (await LogAsync(h, gymId))[^1];
        Assert.Equal((GymLogType.Deleted, "Blockhaus", 4), (last.Type, last.Details, (await LogAsync(h, gymId)).Count));

        await using var db = h.CreateContext();
        Assert.False(await db.Gyms.AnyAsync());
        Assert.Null(await db.Walls.Where(x => x.Id == h.WallId).Select(x => x.GymId).SingleAsync());

        // Each time the wall's visitors lost it or got it back, its activity says so, once, and never names the app admin.
        var told = (await db.ActivityLog.Where(e => e.WallId == h.WallId).ToListAsync()).OrderBy(e => e.Timestamp).ToList();
        Assert.Equal([ActivityType.WallMadePrivate, ActivityType.WallMadePublic, ActivityType.WallMadePrivate], told.Select(e => e.Type));
        Assert.All(told, e => Assert.Equal(GhostUser.Id, e.UserId));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ADeletedGymsWall_GetsAnEntryOnlyForItsOwnSwitch(bool madePublicByItsOwner)
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var root = GymKit.ServiceAs(h, await GymKit.AccountAsync(h, "root", appAdmin: true));
        var (gymId, _) = await GymKit.GymAsync(h);
        await GymKit.PutWallIntoAsync(h, gymId);
        await using var db = h.CreateContext();
        if (madePublicByItsOwner)
        {
            await db.Walls.IgnoreQueryFilters().Where(w => w.Id == h.WallId).ExecuteUpdateAsync(s => s.SetProperty(w => w.IsPublic, true));
        }

        await GymKit.HideAsync(h, gymId);
        await root.DeleteAsync(gymId, "Blockhaus");

        // Its owner's own switch ends with the gym; a wall that was only public through the hidden gym has nothing to say.
        Assert.Equal(madePublicByItsOwner ? 1 : 0, await db.ActivityLog.CountAsync(e => e.WallId == h.WallId));
    }

    private static async Task<List<GymLogEntry>> LogAsync(WallTestHarness h, Guid gymId)
    {
        await using var db = h.CreateContext();
        return (await db.GymLog.Where(e => e.GymId == gymId).ToListAsync()).OrderBy(e => e.Timestamp).ToList();
    }
}
