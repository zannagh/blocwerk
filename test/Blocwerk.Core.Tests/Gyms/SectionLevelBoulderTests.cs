// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Gyms.Levels;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>Boulders in a gym with grades of its own, added and changed by the web and by older apps.</summary>
public sealed class SectionLevelBoulderTests
{
    private static readonly SectionBoulderInput Red = new(null, "red");

    [Theory]
    [InlineData("5", null, "5", "6B", false)]
    [InlineData("5", "6C", "5", "6C", true)]
    [InlineData(null, "6C", "6", "6C", true)]
    [InlineData(null, "V3", "4", "6A+", true)]
    public async Task ANewBoulder_HasALevel_AndCountsAsItsOwnGradeOrTheLevels(
        string? picked, string? grade, string level, string counted, bool exact)
    {
        using var h = new WallTestHarness();
        var (w, levels) = await OnAsync(h);
        var service = SectionBoulderServiceTests.BouldersAs(h, w.Moderator);

        var added = await service.AddAsync(w.SectionId, Red with { Grade = grade, LevelId = picked is null ? null : levels[picked] });

        var stored = await GradeLevelKit.BoulderAsync(h, added.Id);
        Assert.Equal((levels[level], counted, exact), (stored.GradeLevelId!.Value, stored.Grade, stored.GradeIsExact));
    }

    [Fact]
    public async Task AnOlderAppThatOnlyRenames_KeepsTheRoughGrade_AndOneThatRegradesMakesItExact()
    {
        using var h = new WallTestHarness();
        var (w, levels) = await OnAsync(h);
        var service = SectionBoulderServiceTests.BouldersAs(h, w.Moderator);
        var added = await service.AddAsync(w.SectionId, Red with { LevelId = levels["5"] });

        await service.EditAsync(added.Id, Red with { Grade = "V4-", Name = "Dach" });
        var renamed = await GradeLevelKit.BoulderAsync(h, added.Id);
        await service.EditAsync(added.Id, Red with { Grade = "6B+" });
        var within = await GradeLevelKit.BoulderAsync(h, added.Id);
        await service.EditAsync(added.Id, Red with { Grade = "7A" });
        var past = await GradeLevelKit.BoulderAsync(h, added.Id);

        Assert.Equal((levels["5"], "6B", false), (renamed.GradeLevelId!.Value, renamed.Grade, renamed.GradeIsExact));
        Assert.Equal((levels["5"], "6B+", true), (within.GradeLevelId!.Value, within.Grade, within.GradeIsExact));
        Assert.Equal((levels["7"], "7A", true), (past.GradeLevelId!.Value, past.Grade, past.GradeIsExact));
    }

    [Fact]
    public async Task AClimber_PicksALevel_ButNotHowHardWithinIt()
    {
        using var h = new WallTestHarness();
        var (w, levels) = await OnAsync(h);
        await using (var db = h.CreateContext())
        {
            await db.Gyms.Where(g => g.Id == w.GymId).ExecuteUpdateAsync(s => s.SetProperty(g => g.ClimbersAddBoulders, true));
        }

        var service = SectionBoulderServiceTests.BouldersAs(h, await GymKit.AccountAsync(h, "climber"));
        var five = Red with { LevelId = levels["5"] };

        var refused = await Assert.ThrowsAsync<UserFacingException>(() => service.AddAsync(w.SectionId, five with { Grade = "6C" }));
        var added = await service.AddAsync(w.SectionId, five);
        await Assert.ThrowsAsync<UserFacingException>(() => service.EditAsync(added.Id, Red with { LevelId = levels["6"] }));

        Assert.Equal(SectionBoulderService.GradeIsTheGymsMessage, refused.Message);
        Assert.Equal("6B", added.Grade);
    }

    [Fact]
    public async Task ARetiredLevel_IsNotPickedAnew_AndWithTheGradesOffANewGradeIsItsOwn()
    {
        using var h = new WallTestHarness();
        var (w, levels) = await OnAsync(h);
        var service = SectionBoulderServiceTests.BouldersAs(h, w.Moderator);
        var table = GradeLevelKit.LevelsAs(h, w.Moderator);
        var added = await service.AddAsync(w.SectionId, Red with { LevelId = levels["5"] });
        await table.SaveNowAsync(w.GymId, (await GradeLevelKit.RowsAsync(table, w.GymId)).Where(r => r.Name != "5").ToList());

        await Assert.ThrowsAsync<UserFacingException>(() => service.AddAsync(w.SectionId, Red with { LevelId = levels["5"] }));
        await service.EditAsync(added.Id, Red with { LevelId = levels["5"] });
        await table.SwitchOffAsync(w.GymId);
        await service.EditAsync(added.Id, Red with { Grade = "6B+" });

        var stored = await GradeLevelKit.BoulderAsync(h, added.Id);
        Assert.Equal((levels["5"], "6B+", true), (stored.GradeLevelId!.Value, stored.Grade, stored.GradeIsExact));
    }

    [Fact]
    public async Task TheGymsDecisionOnADispute_IsItsOwnGrade_AndLeavesTheLevel()
    {
        using var h = new WallTestHarness();
        var (w, levels) = await OnAsync(h);
        var service = SectionBoulderServiceTests.BouldersAs(h, w.Moderator);
        var added = await service.AddAsync(w.SectionId, Red with { LevelId = levels["5"] });
        h.ActingUser = w.Moderator;

        await new GradeVoteService(h.DbContextFactory, h.CurrentUser, NullLogger.Instance)
            .DecideAsync(added.Id, new GradeDecision("6C"));

        var stored = await GradeLevelKit.BoulderAsync(h, added.Id);
        Assert.Equal((levels["5"], "6C", true), (stored.GradeLevelId!.Value, stored.Grade, stored.GradeIsExact));
    }

    [Fact]
    public async Task ABoulderBroughtBack_FollowsWhatItsLevelCountsAsNow()
    {
        using var h = new WallTestHarness();
        var (w, levels) = await OnAsync(h);
        var service = SectionBoulderServiceTests.BouldersAs(h, w.Moderator);
        var table = GradeLevelKit.LevelsAs(h, w.Moderator);
        var added = await service.AddAsync(w.SectionId, Red with { LevelId = levels["5"] });
        await service.ArchiveAsync(added.Id);
        var rows = await GradeLevelKit.RowsAsync(table, w.GymId);
        rows[4] = rows[4] with { CountsAs = "6B+" };
        await table.SaveNowAsync(w.GymId, rows);

        await service.BringBackAsync(added.Id);

        Assert.Equal("6B+", (await GradeLevelKit.BoulderAsync(h, added.Id)).Grade);
    }

    // The section's gym with the eight levels on, and their ids by name.
    private static async Task<(SectionWorld World, Dictionary<string, Guid> Levels)> OnAsync(WallTestHarness h)
    {
        var w = await SectionKit.WorldAsync(h);
        await GradeLevelKit.GradeAsync(h, w.BoulderId, "6A");
        var table = GradeLevelKit.LevelsAs(h, w.Moderator);
        await table.SaveNowAsync(w.GymId, GradeLevelRules.Eight);
        await table.SwitchOnNowAsync(w.GymId, true);
        return (w, (await table.GetAsync(w.GymId)).Levels.ToDictionary(l => l.Name, l => l.Id));
    }
}
