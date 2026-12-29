// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Gyms.Levels;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>Switching a gym's own grades on and off, and changing its table later.</summary>
public sealed class GymGradeLevelServiceTests
{
    [Fact]
    public async Task OnlyTheGymsPeople_SeeAndChangeTheTable()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var stranger = GradeLevelKit.LevelsAs(h, await GymKit.AccountAsync(h, "climber"));

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => stranger.GetAsync(w.GymId));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => stranger.SaveAsync(w.GymId, GradeLevelRules.Eight, string.Empty));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => stranger.SwitchOnAsync(w.GymId, true, string.Empty));
    }

    [Theory]
    [InlineData(true, "6C", true)]
    [InlineData(false, "6C", false)]
    public async Task SwitchingOn_GivesTheFittingLevel_AndKeepsOrRoughensTheGrade(bool exact, string grade, bool isExact)
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await GradeLevelKit.GradeAsync(h, w.BoulderId, "6C+");
        var levels = GradeLevelKit.LevelsAs(h, w.Moderator);
        await levels.SaveNowAsync(w.GymId, GradeLevelRules.Eight);
        var expected = exact ? "6C+" : grade;

        var preview = Assert.Single(await levels.PreviewSwitchOnAsync(w.GymId, exact));
        await levels.SwitchOnNowAsync(w.GymId, exact);

        var boulder = await GradeLevelKit.BoulderAsync(h, w.BoulderId);
        var table = await levels.GetAsync(w.GymId);
        Assert.Equal(("6", "6C+", expected), (table.Levels.Single(l => l.Id == preview.LevelId).Name, preview.Grade, preview.NewGrade));
        Assert.Equal((true, preview.LevelId, isExact, expected), (table.IsOn, boulder.GradeLevelId, boulder.GradeIsExact, boulder.Grade));

        await levels.SwitchOffAsync(w.GymId);
        var after = await GradeLevelKit.BoulderAsync(h, w.BoulderId);
        Assert.Equal((preview.LevelId, expected), (after.GradeLevelId, after.Grade));
    }

    [Fact]
    public async Task SwitchingOn_TakesACorrectionForASingleBoulder()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await GradeLevelKit.GradeAsync(h, w.BoulderId, "6B");
        var levels = GradeLevelKit.LevelsAs(h, w.Moderator);
        await levels.SaveNowAsync(w.GymId, GradeLevelRules.Eight);
        var six = (await levels.GetAsync(w.GymId)).Levels.Single(l => l.Name == "6");

        await levels.SwitchOnNowAsync(w.GymId, false, new Dictionary<Guid, Guid> { [w.BoulderId] = six.Id });

        var boulder = await GradeLevelKit.BoulderAsync(h, w.BoulderId);
        Assert.Equal((six.Id, "6C"), (boulder.GradeLevelId!.Value, boulder.Grade));
    }

    [Fact]
    public async Task SwitchingOnAgain_LeavesAnArchivedBouldersRoughGradeAsItWas()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await GradeLevelKit.GradeAsync(h, w.BoulderId, "6B");
        var levels = GradeLevelKit.LevelsAs(h, w.Moderator);
        await levels.SaveNowAsync(w.GymId, GradeLevelRules.Eight);
        await levels.SwitchOnNowAsync(w.GymId, false);
        await using (var db = h.CreateContext())
        {
            await db.Boulders.IgnoreQueryFilters().Where(b => b.Id == w.BoulderId).ExecuteUpdateAsync(s => s.SetProperty(b => b.IsArchived, true));
        }

        await levels.SwitchOffAsync(w.GymId);
        var rows = await GradeLevelKit.RowsAsync(levels, w.GymId);
        rows[4] = rows[4] with { CountsAs = "6B+" };
        await levels.SaveNowAsync(w.GymId, rows);
        await levels.SwitchOnNowAsync(w.GymId, true);

        var boulder = await GradeLevelKit.BoulderAsync(h, w.BoulderId);
        Assert.Equal((false, "6B"), (boulder.GradeIsExact, boulder.Grade));
    }

    [Theory]
    [InlineData(false, "6B+")]
    [InlineData(true, "6B")]
    public async Task ANewCountsAs_MovesBouldersWithOnlyALevel_AndTheirOpenVotes(bool exact, string after)
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await GradeLevelKit.GradeAsync(h, w.BoulderId, "6B");
        var climber = await GymKit.AccountAsync(h, "climber");
        await using (var db = h.CreateContext())
        {
            db.GradeVotes.Add(new GradeVote { BoulderId = w.BoulderId, UserId = climber.Id, Grade = "7A", Against = "6B" });
            db.GradeDiscussions.Add(new GradeDiscussion { BoulderId = w.BoulderId, SetGrade = "6B" });
            db.Attempts.Add(new Attempt { BoulderId = w.BoulderId, UserId = climber.Id });
            await db.SaveChangesAsync();
        }

        var levels = GradeLevelKit.LevelsAs(h, w.Moderator);
        await levels.SaveNowAsync(w.GymId, GradeLevelRules.Eight);
        await levels.SwitchOnNowAsync(w.GymId, exact);
        var rows = await GradeLevelKit.RowsAsync(levels, w.GymId);
        rows[4] = rows[4] with { CountsAs = "6B+" };
        rows[5] = rows[5] with { CountsAs = "6C+" };

        var preview = await levels.PreviewAsync(w.GymId, rows);
        var saved = await levels.SaveNowAsync(w.GymId, rows);

        Assert.Equal(preview, saved);
        Assert.Equal(exact ? [] : [new GradeLevelChange("6B", "6B+", 1)], saved);
        Assert.Equal(after, (await GradeLevelKit.BoulderAsync(h, w.BoulderId)).Grade);
        await using var read = h.CreateContext();
        var vote = await read.GradeVotes.IgnoreQueryFilters().SingleAsync();
        var talk = await read.GradeDiscussions.IgnoreQueryFilters().SingleAsync();
        Assert.Equal((after, "7A", after, null), (vote.Against, vote.Grade, talk.SetGrade, talk.ResolvedAt));
    }

    [Fact]
    public async Task ALevelLeftOut_IsRetiredWhenABoulderHasIt_ElseGone_AndCanBeOfferedAgain()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await GradeLevelKit.GradeAsync(h, w.BoulderId, "6B");
        var levels = GradeLevelKit.LevelsAs(h, w.Moderator);
        await levels.SaveNowAsync(w.GymId, GradeLevelRules.Eight);
        await levels.SwitchOnNowAsync(w.GymId, true);
        var rows = await GradeLevelKit.RowsAsync(levels, w.GymId);
        var used = rows[4];

        await levels.SaveNowAsync(w.GymId, rows.Where((_, i) => i is not (0 or 4)).ToList());

        var table = await levels.GetAsync(w.GymId);
        Assert.Equal((7, "5"), (table.Levels.Count, table.Levels.Single(l => l.IsRetired).Name));
        Assert.Equal(used.Id, (await GradeLevelKit.BoulderAsync(h, w.BoulderId)).GradeLevelId);

        var back = await GradeLevelKit.RowsAsync(levels, w.GymId);
        back.Insert(3, used);
        await levels.SaveNowAsync(w.GymId, back);
        Assert.DoesNotContain((await levels.GetAsync(w.GymId)).Levels, l => l.IsRetired);
    }
}
