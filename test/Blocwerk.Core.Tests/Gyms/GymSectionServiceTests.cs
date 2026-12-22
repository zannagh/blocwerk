// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>Adding, renaming and archiving the sections of a gym, and who may.</summary>
public sealed class GymSectionServiceTests
{
    [Fact]
    public async Task AModeratorAddsASection_WhichBelongsToTheGymsOwner_AndHasNoMemberAndNoLink()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);

        var stored = await SectionKit.StoredAsync(h, w.SectionId);
        Assert.Equal((WallKind.Section, w.GymId, w.Owner.Id, true), (stored.Kind, stored.GymId, stored.OwnerId, stored.IsActive));
        Assert.Null(stored.ShareToken);
        Assert.Null(stored.JoinToken);
        await using var db = h.CreateContext();
        Assert.False(await db.WallMembers.IgnoreQueryFilters().AnyAsync(m => m.WallId == w.SectionId));
        Assert.Equal([new GymSectionView(w.SectionId, "Cave", false, 1)], await SectionKit.SectionsAs(h, w.Owner).ListAsync(w.GymId));
    }

    [Fact]
    public async Task NobodyElse_SeesOrChangesSections()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var kiosk = Substitute.For<IKioskContext>();
        kiosk.IsKiosk.Returns(true);
        var suspended = await GymKit.AccountAsync(h, "suspended", suspended: true);
        await using (var db = h.CreateContext())
        {
            db.GymMembers.Add(new GymMember { GymId = w.GymId, UserId = suspended.Id, Role = GymRole.Admin });
            await db.SaveChangesAsync();
        }

        var onKiosk = SectionKit.SectionsAs(h, w.Moderator, kiosk);
        await Assert.ThrowsAsync<KioskRestrictedException>(() => onKiosk.ListAsync(w.GymId));
        await Assert.ThrowsAsync<KioskRestrictedException>(() => onKiosk.AddAsync(w.GymId, "Mine"));
        await Assert.ThrowsAsync<KioskRestrictedException>(() => onKiosk.RenameAsync(w.SectionId, "Mine"));
        await Assert.ThrowsAsync<KioskRestrictedException>(() => onKiosk.SetArchivedAsync(w.SectionId, true));

        var refused = new[]
        {
            SectionKit.SectionsAs(h, await GymKit.AccountAsync(h, "stranger")),
            SectionKit.SectionsAs(h, await GymKit.AccountAsync(h, "root", appAdmin: true)),
            SectionKit.SectionsAs(h, (await GymKit.GymAsync(h, "Another gym")).Owner),
            SectionKit.SectionsAs(h, suspended),
        };
        foreach (var service in refused)
        {
            await Assert.ThrowsAnyAsync<UnauthorizedAccessException>(() => service.ListAsync(w.GymId));
            await Assert.ThrowsAnyAsync<UnauthorizedAccessException>(() => service.AddAsync(w.GymId, "Mine"));
            await Assert.ThrowsAnyAsync<UnauthorizedAccessException>(() => service.RenameAsync(w.SectionId, "Mine"));
            await Assert.ThrowsAnyAsync<UnauthorizedAccessException>(() => service.SetArchivedAsync(w.SectionId, true));
        }

        var stored = await SectionKit.StoredAsync(h, w.SectionId);
        Assert.Equal(("Cave", true), (stored.Name, stored.IsActive));
    }

    [Fact]
    public async Task AHomeWall_IsNoSection_EvenForTheGymsAdmin()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var (gymId, owner) = await GymKit.GymAsync(h);
        await GymKit.PutWallIntoAsync(h, gymId);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => SectionKit.SectionsAs(h, owner).RenameAsync(h.WallId, "Mine"));
        Assert.Empty(await SectionKit.SectionsAs(h, owner).ListAsync(gymId));
    }

    [Fact]
    public async Task ANameIsNeeded_Allowed_AndFreeAmongTheOpenSections()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var service = SectionKit.SectionsAs(h, w.Moderator);

        Assert.Equal(GymSectionService.NameMessage, (await Assert.ThrowsAsync<UserFacingException>(() => service.AddAsync(w.GymId, "  "))).Message);
        Assert.Equal(GymSectionService.NameMessage, (await Assert.ThrowsAsync<UserFacingException>(() => service.AddAsync(w.GymId, new string('a', 65)))).Message);
        Assert.Equal(GymSectionService.SameNameMessage, (await Assert.ThrowsAsync<UserFacingException>(() => service.AddAsync(w.GymId, " cave "))).Message);

        await service.SetArchivedAsync(w.SectionId, true);
        var second = await service.AddAsync(w.GymId, "Cave");
        Assert.Equal([(second.Id, false), (w.SectionId, true)], (await service.ListAsync(w.GymId)).Select(s => (s.Id, s.IsArchived)));
        Assert.Equal(GymSectionService.SameNameMessage, (await Assert.ThrowsAsync<UserFacingException>(() => service.SetArchivedAsync(w.SectionId, false))).Message);

        await service.RenameAsync(second.Id, "Slab");
        await service.SetArchivedAsync(w.SectionId, false);
        Assert.Equal(["Cave", "Slab"], (await service.ListAsync(w.GymId)).Select(s => s.Name));

        await using var db = h.CreateContext();
        Assert.Equal(
            [(GymLogType.SectionAdded, "Cave"), (GymLogType.SectionArchived, "Cave"), (GymLogType.SectionAdded, "Cave"), (GymLogType.SectionRenamed, "Slab"), (GymLogType.SectionReopened, "Cave")],
            (await db.GymLog.Where(e => e.GymId == w.GymId && e.ActorId == w.Moderator.Id).ToListAsync()).OrderBy(e => e.Timestamp).Select(e => (e.Type, e.Details)));
    }

    [Fact]
    public async Task AGymHasAMostOfSections()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await using (var db = h.CreateContext())
        {
            db.Walls.AddRange(Enumerable.Range(1, GymSectionService.MaxPerGym - 1).Select(i =>
                new Wall { Name = "S" + i, OwnerId = w.Owner.Id, GymId = w.GymId, Kind = WallKind.Section, UnderMaintenance = true }));
            await db.SaveChangesAsync();
        }

        var refused = await Assert.ThrowsAsync<UserFacingException>(() => SectionKit.SectionsAs(h, w.Moderator).AddAsync(w.GymId, "One more"));
        Assert.Equal(GymSectionService.LimitMessage, refused.Message);
    }

    [Fact]
    public Task AVersionFromBeforeSections_FindsNoPublicWallInThem_AndCannotOpenOne() => OlderVersionAsync(new WallTestHarness());

    [Fact]
    public Task NobodyTakesOverASectionsUpdateMode_AndAnAdminsAccountIsDeleted() => UpdateModeHolderAsync(new WallTestHarness());

    [Fact]
    public Task ASectionWithoutAGym_IsRefusedByTheDatabase() => WithoutGymAsync(new WallTestHarness());

    internal static async Task OlderVersionAsync(WallTestHarness harness)
    {
        using var h = harness;
        var w = await SectionKit.WorldAsync(h);
        await using var db = h.CreateContext();
        var ofTheGym = db.Walls.IgnoreQueryFilters().Where(x => x.IsPublic || (x.Gym != null && !x.Gym.IsHidden));

        // What such a version shows to everybody: PublicWalls.OnlyPublic, without the kind it does not know.
        Assert.Equal(w.SectionId, (await ofTheGym.SingleAsync()).Id);
        Assert.Empty(await ofTheGym.Where(x => !x.UnderMaintenance).ToListAsync());

        // Its switch for update mode.
        var refused = await Record.ExceptionAsync(() => db.Walls.IgnoreQueryFilters().Where(x => x.Id == w.SectionId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.UnderMaintenance, false)));
        Assert.Contains(BlocwerkDbContext.SectionInUpdateModeConstraint, refused?.Message, StringComparison.Ordinal);
    }

    internal static async Task UpdateModeHolderAsync(WallTestHarness harness)
    {
        using var h = harness;
        var w = await SectionKit.WorldAsync(h);
        await h.SeedWallAsync();
        var admin = await GymKit.AccountAsync(h, "admin");
        await using (var db = h.CreateContext())
        {
            db.GymMembers.Add(new GymMember { GymId = w.GymId, UserId = admin.Id, Role = GymRole.Admin });
            db.WallMembers.Add(new WallMember { WallId = h.WallId, UserId = admin.Id, Role = WallRole.Admin });
            await db.SaveChangesAsync();

            // What a version from before sections writes when an admin switches update mode on where it already is.
            var refused = await Record.ExceptionAsync(() => db.Walls.IgnoreQueryFilters().Where(x => x.Id == w.SectionId)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.UnderMaintenance, true).SetProperty(x => x.MaintenanceByUserId, admin.Id)));
            Assert.Contains(BlocwerkDbContext.SectionInUpdateModeConstraint, refused?.Message, StringComparison.Ordinal);
        }

        h.ActingUser = admin;
        await h.WallService.SetMaintenanceAsync(h.WallId, true);
        Assert.Equal((true, admin.Id), await UpdateModeAsync(h, h.WallId));

        Assert.True(await DeletionFixture.CreateService(h, h.BetaStorage).DeleteAsync(admin.Id));

        Assert.Equal((false, null), await UpdateModeAsync(h, h.WallId));
        Assert.Equal((true, null), await UpdateModeAsync(h, w.SectionId));
    }

    private static async Task<(bool On, Guid? By)> UpdateModeAsync(WallTestHarness h, Guid wallId)
    {
        await using var db = h.CreateContext();
        var wall = await db.Walls.IgnoreQueryFilters().AsNoTracking().SingleAsync(x => x.Id == wallId);
        return (wall.UnderMaintenance, wall.MaintenanceByUserId);
    }

    internal static async Task WithoutGymAsync(WallTestHarness harness)
    {
        using var h = harness;
        var owner = await GymKit.AccountAsync(h, "owner");
        await using var db = h.CreateContext();
        db.Walls.Add(new Wall { Name = "Nowhere", OwnerId = owner.Id, Kind = WallKind.Section, UnderMaintenance = true });
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }
}
