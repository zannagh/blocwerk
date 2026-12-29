// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Grades;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Gyms.Levels;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>What a gym chose for single boulders survives switching off and on and later changes of the table.</summary>
public sealed class GymGradeLevelChoiceTests
{
    [Fact]
    public async Task AGradeSetOnALevelledBoulder_IsItsOwn_AndNoTableChangeOrSwitchingTakesItBack()
    {
        using var h = new WallTestHarness();
        var (w, table, levels) = await OnAsync(h, exact: false);
        await table.SwitchOffAsync(w.GymId);
        await SectionBoulderServiceTests.BouldersAs(h, w.Moderator).EditAsync(w.BoulderId, new SectionBoulderInput("7A", "red"));
        await table.SwitchOnNowAsync(w.GymId, false);

        var after = await GradeLevelKit.BoulderAsync(h, w.BoulderId);

        Assert.Equal(("7A", true, levels["7"]), (after.Grade, after.GradeIsExact, after.GradeLevelId!.Value));
    }

    [Fact]
    public async Task ADecidedGrade_IsItsOwn()
    {
        using var h = new WallTestHarness();
        var (w, table, _) = await OnAsync(h, exact: false);
        h.ActingUser = w.Moderator;
        await new GradeVoteService(h.DbContextFactory, h.CurrentUser, NullLogger.Instance)
            .DecideAsync(w.BoulderId, new GradeDecision("6B+"));
        var rows = await GradeLevelKit.RowsAsync(table, w.GymId);
        rows[4] = rows[4] with { CountsAs = "6A+" };
        rows[3] = rows[3] with { CountsAs = "5+" };
        rows[2] = rows[2] with { CountsAs = "5" };

        await table.SaveNowAsync(w.GymId, rows);

        var after = await GradeLevelKit.BoulderAsync(h, w.BoulderId);
        Assert.Equal(("6B+", true), (after.Grade, after.GradeIsExact));
    }

    [Fact]
    public async Task ADecidedGrade_OutsideTheLevelsRange_KeepsTheLevel()
    {
        using var h = new WallTestHarness();
        var (w, _, levels) = await OnAsync(h, exact: false);
        h.ActingUser = w.Moderator;

        await new GradeVoteService(h.DbContextFactory, h.CurrentUser, NullLogger.Instance)
            .DecideAsync(w.BoulderId, new GradeDecision("7A"));

        var after = await GradeLevelKit.BoulderAsync(h, w.BoulderId);
        Assert.Equal(("7A", true, levels["5"]), (after.Grade, after.GradeIsExact, after.GradeLevelId!.Value));
    }

    [Theory]
    [InlineData(true, "6B")]
    [InlineData(false, "6B+")]
    public async Task SwitchingOnAgain_WithExactGrades_ChangesNone(bool exact, string expected)
    {
        using var h = new WallTestHarness();
        var (w, table, _) = await OnAsync(h, exact: false);
        await table.SwitchOffAsync(w.GymId);
        var rows = await GradeLevelKit.RowsAsync(table, w.GymId);
        rows[4] = rows[4] with { CountsAs = "6B+" };
        await table.SaveNowAsync(w.GymId, rows);

        await table.SwitchOnNowAsync(w.GymId, exact);

        var after = await GradeLevelKit.BoulderAsync(h, w.BoulderId);
        Assert.Equal((expected, exact), (after.Grade, after.GradeIsExact));
    }

    [Fact]
    public async Task SwitchingOnAgain_KeepsALevelTheGradeLiesOutsideOf()
    {
        using var h = new WallTestHarness();
        var (w, table, levels) = await OnAsync(h, exact: true, grade: "6C+", correctedTo: "5");

        await table.SwitchOffAsync(w.GymId);
        await table.SwitchOnNowAsync(w.GymId, true);

        var after = await GradeLevelKit.BoulderAsync(h, w.BoulderId);
        Assert.Equal(("6C+", levels["5"]), (after.Grade, after.GradeLevelId!.Value));
    }

    [Fact]
    public async Task ASaveThatChangesNoCountsAs_MovesNoBoulder()
    {
        using var h = new WallTestHarness();
        var (w, table, _) = await OnAsync(h, exact: false);
        await GradeLevelKit.GradeAsync(h, w.BoulderId, "6C");
        var rows = await GradeLevelKit.RowsAsync(table, w.GymId);
        rows[0] = rows[0] with { Name = "one" };

        Assert.Empty(await table.SaveNowAsync(w.GymId, rows));
        Assert.Equal("6C", (await GradeLevelKit.BoulderAsync(h, w.BoulderId)).Grade);
    }

    [Fact]
    public async Task AChangeMadeToAnOlderTable_IsRefused_AlsoASecondSwitchingOn()
    {
        using var h = new WallTestHarness();
        var (w, table, _) = await OnAsync(h, exact: true);
        var seen = (await table.GetAsync(w.GymId)).Stamp;
        var rows = await GradeLevelKit.RowsAsync(table, w.GymId);
        rows.Add(new GradeLevelRow(null, "9", "8A", null, "8A"));
        rows[7] = rows[7] with { To = "7C+" };
        await table.SaveAsync(w.GymId, rows, seen);

        var stale = await Assert.ThrowsAsync<UserFacingException>(() => table.SaveAsync(w.GymId, rows.Take(8).ToList(), seen));
        await Assert.ThrowsAsync<UserFacingException>(() => table.SwitchOnNowAsync(w.GymId, true));

        Assert.Equal(GymGradeLevelService.ChangedMessage, stale.Message);
        Assert.Equal(9, (await table.GetAsync(w.GymId)).Levels.Count);
    }

    // The section's gym with the eight levels on and one boulder of this grade, and the levels' ids by name.
    private static async Task<(SectionWorld World, GymGradeLevelService Table, Dictionary<string, Guid> Levels)> OnAsync(
        WallTestHarness h, bool exact, string grade = "6B", string? correctedTo = null)
    {
        var w = await SectionKit.WorldAsync(h);
        await GradeLevelKit.GradeAsync(h, w.BoulderId, grade);
        var table = GradeLevelKit.LevelsAs(h, w.Moderator);
        await table.SaveNowAsync(w.GymId, GradeLevelRules.Eight);
        var levels = (await table.GetAsync(w.GymId)).Levels.ToDictionary(l => l.Name, l => l.Id);
        await table.SwitchOnNowAsync(
            w.GymId, exact, correctedTo is null ? null : new Dictionary<Guid, Guid> { [w.BoulderId] = levels[correctedTo] });
        return (w, table, levels);
    }
}
