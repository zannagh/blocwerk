// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms.Levels;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>Which boulders and people a gym's grades reach.</summary>
public sealed class GymGradeLevelScopeTests
{
    [Fact]
    public async Task EverySectionOfTheGym_IsGraded_ASprayWallAndAnotherGymAreNot()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var second = await SectionKit.SectionsAs(h, w.Moderator).AddAsync(w.GymId, "Slab");
        var (_, otherOwner) = await GymKit.GymAsync(h, "Another gym");
        var spray = await BoulderOnAsync(h, new Wall { Name = "Spray", GymId = w.GymId, OwnerId = w.Owner.Id }, w.Owner.Id);
        var slab = await BoulderOnAsync(h, null, w.Owner.Id, second.Id);
        await GradeLevelKit.GradeAsync(h, w.BoulderId, "6B");
        var table = GradeLevelKit.LevelsAs(h, w.Moderator);
        await table.SaveNowAsync(w.GymId, GradeLevelRules.Eight);

        await table.SwitchOnNowAsync(w.GymId, false);

        Assert.NotNull((await GradeLevelKit.BoulderAsync(h, w.BoulderId)).GradeLevelId);
        Assert.NotNull((await GradeLevelKit.BoulderAsync(h, slab)).GradeLevelId);
        Assert.Null((await GradeLevelKit.BoulderAsync(h, spray)).GradeLevelId);
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => GradeLevelKit.LevelsAs(h, otherOwner).GetAsync(w.GymId));
    }

    [Fact]
    public async Task ALevelOfAnotherGym_CannotBeChanged_NorPicked()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var (otherId, otherOwner) = await GymKit.GymAsync(h, "Another gym");
        var theirs = GradeLevelKit.LevelsAs(h, otherOwner);
        await theirs.SaveNowAsync(otherId, GradeLevelRules.Eight);
        var foreign = (await theirs.GetAsync(otherId)).Levels[0];
        var table = GradeLevelKit.LevelsAs(h, w.Moderator);
        await table.SaveNowAsync(w.GymId, GradeLevelRules.Eight);
        var rows = await GradeLevelKit.RowsAsync(table, w.GymId);
        rows[0] = rows[0] with { Id = foreign.Id };

        await Assert.ThrowsAsync<UserFacingException>(() => table.SaveNowAsync(w.GymId, rows));
        await Assert.ThrowsAsync<UserFacingException>(() => table.SwitchOnNowAsync(
            w.GymId, true, new Dictionary<Guid, Guid> { [w.BoulderId] = foreign.Id }));
        Assert.Equal("1", (await theirs.GetAsync(otherId)).Levels[0].Name);
    }

    [Fact]
    public async Task ASuspendedModerator_ChangesNothing_AndEachChangeIsInTheGymsLog()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var table = GradeLevelKit.LevelsAs(h, w.Moderator);
        await table.SaveNowAsync(w.GymId, GradeLevelRules.Eight);
        await table.SwitchOnNowAsync(w.GymId, true);
        await table.SwitchOffAsync(w.GymId);
        await using (var db = h.CreateContext())
        {
            var types = await db.GymLog.Where(e => e.GymId == w.GymId && e.Type >= GymLogType.GradeLevelsChanged)
                .Select(e => e.Type).ToListAsync();
            Assert.Equal(
                [GymLogType.GradeLevelsChanged, GymLogType.GradeLevelsOn, GymLogType.GradeLevelsOff], types.Order());
            await db.Users.Where(u => u.Id == w.Moderator.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.SuspendedAt, DateTimeOffset.UtcNow));
        }

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => table.SwitchOffAsync(w.GymId));
    }

    [Fact]
    public async Task ADeletedGym_TakesItsLevelsAlong()
    {
        using var h = new WallTestHarness();
        var (gymId, owner) = await GymKit.GymAsync(h, "Blockhaus");
        await GradeLevelKit.LevelsAs(h, owner).SaveNowAsync(gymId, GradeLevelRules.Eight);
        await using var db = h.CreateContext();

        await db.Gyms.Where(g => g.Id == gymId).ExecuteDeleteAsync();

        Assert.Empty(await db.GymGradeLevels.ToListAsync());
    }

    private static async Task<Guid> BoulderOnAsync(WallTestHarness h, Wall? wall, Guid creator, Guid? wallId = null)
    {
        await using var db = h.CreateContext();
        if (wall is not null)
        {
            db.Walls.Add(wall);
        }

        var boulder = new Boulder { WallId = wall?.Id ?? wallId!.Value, Name = "One", CreatedByUserId = creator, Grade = "6A" };
        db.Boulders.Add(boulder);
        await db.SaveChangesAsync();
        return boulder.Id;
    }
}
