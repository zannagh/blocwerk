// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>A section's owner is its gym's owner through every change of that owner, and a gym with sections is not deleted.</summary>
public sealed class GymSectionOwnerTests
{
    [Fact]
    public async Task HandingTheGymOver_HandsItsSectionsOver()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var (root, ben) = (await GymKit.AccountAsync(h, "root", appAdmin: true), await GymKit.AccountAsync(h, "ben"));

        await GymKit.ServiceAs(h, root).HandOverAsync(w.GymId, ben.Id);

        Assert.Equal(ben.Id, (await SectionKit.StoredAsync(h, w.SectionId)).OwnerId);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ErasingTheOwner_KeepsTheSection_ForTheHeirOrWithTheHiddenGym(bool heir)
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var admin = await GymKit.AccountAsync(h, "admin");
        await using (var db = h.CreateContext())
        {
            if (heir)
            {
                db.GymMembers.Add(new GymMember { GymId = w.GymId, UserId = admin.Id, Role = GymRole.Admin });
                await db.SaveChangesAsync();
            }

            h.ActingUser = await db.Users.SingleAsync(u => u.Id == w.Owner.Id);
        }

        Assert.True(await DeletionFixture.CreateService(h, h.BetaStorage).DeleteAsync(w.Owner.Id));

        await using var after = h.CreateContext();
        var gym = await after.Gyms.IgnoreQueryFilters().SingleAsync(g => g.Id == w.GymId);
        var section = await SectionKit.StoredAsync(h, w.SectionId);
        Assert.Equal(heir ? admin.Id : w.Owner.Id, gym.OwnerId);
        Assert.Equal((gym.OwnerId, w.GymId, WallKind.Section), (section.OwnerId, section.GymId, section.Kind));
        Assert.True(section.UnderMaintenance);
        Assert.True(await after.Boulders.IgnoreQueryFilters().AnyAsync(b => b.Id == w.BoulderId));
    }

    [Fact]
    public async Task MergingTheOwner_MovesGymAndSection()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var target = await GymKit.AccountAsync(h, "target");

        await new AccountMergeService(h.DbContextFactory, NullLogger<AccountMergeService>.Instance).MergeUsersAsync(w.Owner.Id, target.Id);

        await using var db = h.CreateContext();
        Assert.Equal(target.Id, (await db.Gyms.SingleAsync(g => g.Id == w.GymId)).OwnerId);
        Assert.Equal(target.Id, (await SectionKit.StoredAsync(h, w.SectionId)).OwnerId);
    }

    // A section added after the merge moved the walls, and before it took the gym's lock.
    [Fact]
    public async Task ASectionAddedDuringTheMerge_MovesWithItsGym()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var target = await GymKit.AccountAsync(h, "target");
        await using (var db = h.CreateContext())
        {
            await using var transaction = await db.Database.BeginTransactionAsync();
            await GymAccountChanges.MergeAsync(db, w.Owner.Id, target.Id);
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
        }

        Assert.Equal(target.Id, (await SectionKit.StoredAsync(h, w.SectionId)).OwnerId);
    }

    [Fact]
    public async Task AShownGym_IsNotDeleted_AndAHiddenOneIs()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var service = GymKit.ServiceAs(h, await GymKit.AccountAsync(h, "root", appAdmin: true));

        Assert.Equal(GymService.NotHiddenMessage, (await Assert.ThrowsAsync<UserFacingException>(() => service.DeleteAsync(w.GymId, "Blockhaus"))).Message);
        await service.SetHiddenAsync(w.GymId, true);

        await using var db = h.CreateContext();
        Assert.True((await db.Gyms.IgnoreQueryFilters().SingleAsync(g => g.Id == w.GymId)).IsHidden);
        Assert.False(await db.ActivityLog.IgnoreQueryFilters().AnyAsync(a => a.WallId == w.SectionId && a.Type == ActivityType.WallMadePrivate));

        await service.DeleteAsync(w.GymId, "Blockhaus");
        Assert.False(await db.Gyms.AnyAsync(g => g.Id == w.GymId));
    }

    [Fact]
    public async Task SectionsCountOnTheirOwn_NotAsWalls()
    {
        using var h = new WallTestHarness();
        await SectionKit.WorldAsync(h);
        h.ActingUser = await GymKit.AccountAsync(h, "root", appAdmin: true);

        var overview = await new AdminDashboardService(h.DbContextFactory, h.CurrentUser).GetOverviewAsync();
        Assert.Equal((0, 1), (overview.TotalWalls, overview.TotalSections));
        Assert.Empty(overview.Walls);
    }
}
