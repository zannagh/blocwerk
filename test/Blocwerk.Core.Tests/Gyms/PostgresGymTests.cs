// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>The gym rules whose queries the database translates (the wall filter, the public predicate, the search), on a real PostgreSQL built by the migrations.</summary>
[Trait("Db", "Postgres")]
public sealed class PostgresGymTests
{
    [PostgresFact]
    public async Task AGymRole_IsTheSameRoleOnTheGymsWall() =>
        await GymWallAccessTests.GymRolesReachTheWallAsync(new WallTestHarness(PostgresTestDatabase.Create()));

    [PostgresFact]
    public async Task AGymsWall_IsPublicWithoutItsFlag() =>
        await GymWallAccessTests.GymWallIsPublicAsync(new WallTestHarness(PostgresTestDatabase.Create()));

    [PostgresFact]
    public async Task AGymsSection_IsInNoReadOfWalls_ButTheOneItWasOpenedFor() =>
        await GymSectionClosedTests.FilterAsync(new WallTestHarness(PostgresTestDatabase.Create()));

    [PostgresFact]
    public async Task TwoSectionsRenamedAtOnce_NeverGetTheSameName()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        var w = await SectionKit.WorldAsync(h);
        var other = await SectionKit.SectionsAs(h, w.Moderator).AddAsync(w.GymId, "Slab");

        // The gym's row is held, so both renames start before either ends.
        await using var blocker = h.CreateContext();
        await using var hold = await blocker.Database.BeginTransactionAsync();
        await blocker.Database.ExecuteSqlRawAsync("SELECT 1 FROM \"Gyms\" WHERE \"Id\" = {0} FOR UPDATE", w.GymId);
        var first = PostgresMembershipTests.Capture(SectionKit.SectionsAs(h, w.Moderator).RenameAsync(w.SectionId, "Roof"));
        var second = PostgresMembershipTests.Capture(SectionKit.SectionsAs(h, w.Owner).RenameAsync(other.Id, "Roof"));
        await Task.Delay(500);
        await hold.CommitAsync();
        await Task.WhenAll(first, second);

        Assert.Single((await SectionKit.SectionsAs(h, w.Owner).ListAsync(w.GymId)).Where(s => s.Name == "Roof"));
    }

    [PostgresFact]
    public async Task ClimbsByGrade_NameTheirGym() =>
        await SectionPlacesTests.ByGradeAsync(new WallTestHarness(PostgresTestDatabase.Create()));

    [PostgresFact]
    public async Task ASectionWithoutAGym_IsRefused() =>
        await GymSectionServiceTests.WithoutGymAsync(new WallTestHarness(PostgresTestDatabase.Create()));

    [PostgresFact]
    public async Task AVersionFromBeforeSections_CannotOpenOne() =>
        await GymSectionServiceTests.OlderVersionAsync(new WallTestHarness(PostgresTestDatabase.Create()));

    [PostgresFact]
    public async Task NobodyTakesOverASectionsUpdateMode_AndAnAdminsAccountIsDeleted() =>
        await GymSectionServiceTests.UpdateModeHolderAsync(new WallTestHarness(PostgresTestDatabase.Create()));

    [PostgresFact]
    public async Task AnInvitation_AcceptedByTwoAtOnce_GivesOneRole() =>
        await GymInvitationTests.OneOfTwoAcceptsAsync(new WallTestHarness(PostgresTestDatabase.Create()));

    [PostgresTheory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AHandover_BesideAChangeOfTheNewOwnersRole_LeavesThemAnAdmin(bool remove)
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        var ben = await GymKit.AccountAsync(h, "ben");
        var root = await GymKit.AccountAsync(h, "root", appAdmin: true);
        var (gymId, owner) = await GymKit.GymAsync(h, "Blockhaus", (ben, GymRole.Admin));

        // The gym's row is held, so both changes start before either ends.
        await using var blocker = h.CreateContext();
        await using var hold = await blocker.Database.BeginTransactionAsync();
        await blocker.Database.ExecuteSqlRawAsync("SELECT 1 FROM \"Gyms\" WHERE \"Id\" = {0} FOR UPDATE", gymId);
        var asOwner = GymKit.ServiceAs(h, owner);
        var change = PostgresMembershipTests.Capture(
            remove ? asOwner.RemoveMemberAsync(gymId, ben.Id) : asOwner.SetMemberAsync(gymId, ben.Id, GymRole.Moderator));
        var handover = PostgresMembershipTests.Capture(GymKit.ServiceAs(h, root).HandOverAsync(gymId, ben.Id));
        await using (var watcher = h.CreateContext())
        {
            await PostgresMembershipTests.WaitForLockWaitersAsync(watcher, 2, change, handover);
        }

        await hold.RollbackAsync();
        await change;

        // Whichever came first: the gym is Ben's, and Ben is an admin.
        Assert.Null(await handover);
        await using var db = h.CreateContext();
        Assert.Equal(ben.Id, await db.Gyms.Where(g => g.Id == gymId).Select(g => g.OwnerId).SingleAsync());
        Assert.Contains((ben.Id, GymRole.Admin), await GymKit.RolesAsync(h, gymId));
    }

    [PostgresFact]
    public async Task TheGymsSomebodyClimbedIn_ComeFromEachKindOfClimb() =>
        await GymsClimbedInTests.EachKindAsync(new WallTestHarness(PostgresTestDatabase.Create()));
}
