// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Gyms.Levels;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>Changing and bringing back boulders in a gym with grades of its own.</summary>
public sealed class SectionLevelBoulderChangeTests
{
    private static readonly SectionBoulderInput Red = new(null, "red");

    [Fact]
    public async Task ALevelThatIsNotTheGyms_IsRefused()
    {
        using var h = new WallTestHarness();
        var (w, _) = await OnAsync(h);
        var service = SectionBoulderServiceTests.BouldersAs(h, w.Moderator);
        var (otherId, other) = await GymKit.GymAsync(h, "Kletterbox");
        var theirs = GradeLevelKit.LevelsAs(h, other);
        await theirs.SaveNowAsync(otherId, Blocwerk.Core.Gyms.Levels.GradeLevelRules.Eight);
        var foreign = (await theirs.GetAsync(otherId)).Levels[0].Id;

        await Assert.ThrowsAsync<UserFacingException>(() => service.AddAsync(w.SectionId, Red with { LevelId = foreign }));
        await Assert.ThrowsAsync<UserFacingException>(() => service.EditAsync(w.BoulderId, Red with { LevelId = foreign }));
    }

    [Theory]
    [InlineData("6B")]
    [InlineData("V4-")]
    public async Task AClimbersOlderApp_Renames_WithTheGradeItWasShown(string shown)
    {
        using var h = new WallTestHarness();
        var (w, levels) = await OnAsync(h);
        await using (var db = h.CreateContext())
        {
            await db.Gyms.Where(g => g.Id == w.GymId).ExecuteUpdateAsync(s => s.SetProperty(g => g.ClimbersAddBoulders, true));
        }

        var service = SectionBoulderServiceTests.BouldersAs(h, await GymKit.AccountAsync(h, "climber"));
        var added = await service.AddAsync(w.SectionId, Red with { LevelId = levels["5"] });

        await service.EditAsync(added.Id, Red with { Grade = shown, Name = "Dach" });

        var stored = await GradeLevelKit.BoulderAsync(h, added.Id);
        Assert.Equal(("Dach", "6B", false), (stored.Name, stored.Grade, stored.GradeIsExact));
    }

    [Fact]
    public async Task AGradeInBetween_IsItsOwn_AndFindsItsLevel()
    {
        using var h = new WallTestHarness();
        var (w, levels) = await OnAsync(h);
        var service = SectionBoulderServiceTests.BouldersAs(h, w.Moderator);

        var added = await service.AddAsync(w.SectionId, Red with { Grade = "6A/6A+" });

        var stored = await GradeLevelKit.BoulderAsync(h, added.Id);
        Assert.Equal(("6A/6A+", true), (stored.Grade, stored.GradeIsExact));
        Assert.Equal(levels["4"], stored.GradeLevelId!.Value);
    }

    [Fact]
    public async Task ALevelWithoutAGrade_MakesAnExactBoulderRough()
    {
        using var h = new WallTestHarness();
        var (w, levels) = await OnAsync(h);
        var service = SectionBoulderServiceTests.BouldersAs(h, w.Moderator);
        var added = await service.AddAsync(w.SectionId, Red with { Grade = "6C" });

        await service.EditAsync(added.Id, Red with { LevelId = levels["5"] });

        var stored = await GradeLevelKit.BoulderAsync(h, added.Id);
        Assert.Equal((levels["5"], "6B", false), (stored.GradeLevelId!.Value, stored.Grade, stored.GradeIsExact));
    }

    [Fact]
    public async Task ABoulderWithoutALevel_GetsOne_WhenItIsChanged()
    {
        using var h = new WallTestHarness();
        var (w, levels) = await OnAsync(h);
        await using (var db = h.CreateContext())
        {
            await db.Boulders.IgnoreQueryFilters().Where(b => b.Id == w.BoulderId)
                .ExecuteUpdateAsync(s => s.SetProperty(b => b.GradeLevelId, (Guid?)null).SetProperty(b => b.GradeIsExact, false));
        }

        await SectionBoulderServiceTests.BouldersAs(h, w.Moderator).EditAsync(w.BoulderId, Red with { Name = "Dach" });

        var stored = await GradeLevelKit.BoulderAsync(h, w.BoulderId);
        Assert.Equal((levels["4"], "6A", true), (stored.GradeLevelId!.Value, stored.Grade, stored.GradeIsExact));
    }

    [Fact]
    public async Task AVGradeBesideANewlyPickedLevel_ReadsAsThatLevels()
    {
        using var h = new WallTestHarness();
        var (w, levels) = await OnAsync(h);
        var service = SectionBoulderServiceTests.BouldersAs(h, w.Moderator);
        var added = await service.AddAsync(w.SectionId, Red with { LevelId = levels["5"] });

        await service.EditAsync(added.Id, Red with { LevelId = levels["4"], Grade = "V2" });

        Assert.Equal("6A", (await GradeLevelKit.BoulderAsync(h, added.Id)).Grade);
    }

    [Fact]
    public async Task ALevelSentWhileTheGradesAreOff_IsRefused_AndChangesNothing()
    {
        using var h = new WallTestHarness();
        var (w, levels) = await OnAsync(h);
        var service = SectionBoulderServiceTests.BouldersAs(h, w.Moderator);
        var added = await service.AddAsync(w.SectionId, Red with { LevelId = levels["5"] });
        await GradeLevelKit.LevelsAs(h, w.Moderator).SwitchOffAsync(w.GymId);

        var refused = await Assert.ThrowsAsync<UserFacingException>(() => service.EditAsync(added.Id, Red with { LevelId = levels["6"] }));

        Assert.Equal(GymGradeLevelService.ChangedMessage, refused.Message);
        var stored = await GradeLevelKit.BoulderAsync(h, added.Id);
        Assert.Equal((levels["5"], "6B", false), (stored.GradeLevelId!.Value, stored.Grade, stored.GradeIsExact));
    }

    [Fact]
    public async Task AResetUndone_FollowsTheLevels_AndGivesOneToABoulderWithout()
    {
        using var h = new WallTestHarness();
        var (w, levels) = await OnAsync(h);
        var service = SectionBoulderServiceTests.BouldersAs(h, w.Moderator);
        var table = GradeLevelKit.LevelsAs(h, w.Moderator);
        var rough = await service.AddAsync(w.SectionId, Red with { LevelId = levels["5"] });
        await using (var db = h.CreateContext())
        {
            // As a boulder that was in the archive when the grades were switched on.
            await db.Boulders.IgnoreQueryFilters().Where(b => b.Id == w.BoulderId)
                .ExecuteUpdateAsync(s => s.SetProperty(b => b.GradeLevelId, (Guid?)null).SetProperty(b => b.GradeIsExact, false));
            db.GradeVotes.Add(new GradeVote { BoulderId = rough.Id, UserId = w.Owner.Id, Grade = "6C", Against = "6B" });
            await db.SaveChangesAsync();
        }

        await service.ResetAsync(w.SectionId);
        var rows = await GradeLevelKit.RowsAsync(table, w.GymId);
        rows[4] = rows[4] with { CountsAs = "6B+" };
        await table.SaveNowAsync(w.GymId, rows);
        var reset = (await service.ListAsync(w.SectionId))!.LastReset!;

        await service.UndoResetAsync(w.SectionId, reset.At);

        var followed = await GradeLevelKit.BoulderAsync(h, rough.Id);
        var fitted = await GradeLevelKit.BoulderAsync(h, w.BoulderId);
        Assert.Equal("6B+", followed.Grade);
        Assert.Equal(("6A", true, levels["4"]), (fitted.Grade, fitted.GradeIsExact, fitted.GradeLevelId!.Value));
        await using var check = h.CreateContext();
        Assert.Equal("6B+", (await check.GradeVotes.IgnoreQueryFilters().SingleAsync(v => v.BoulderId == rough.Id)).Against);
    }

    // The section's gym with the eight levels on, and their ids by name.
    private static async Task<(SectionWorld World, Dictionary<string, Guid> Levels)> OnAsync(WallTestHarness h)
    {
        var w = await SectionKit.WorldAsync(h);
        await GradeLevelKit.GradeAsync(h, w.BoulderId, "6A");
        var table = GradeLevelKit.LevelsAs(h, w.Moderator);
        await table.SaveNowAsync(w.GymId, Blocwerk.Core.Gyms.Levels.GradeLevelRules.Eight);
        await table.SwitchOnNowAsync(w.GymId, true);
        return (w, (await table.GetAsync(w.GymId)).Levels.ToDictionary(l => l.Name, l => l.Id));
    }
}
