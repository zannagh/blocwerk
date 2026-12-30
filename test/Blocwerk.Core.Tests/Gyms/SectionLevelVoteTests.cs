// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Gyms.Levels;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Pages.Gyms;
using Microsoft.EntityFrameworkCore;
using static Blocwerk.Core.Tests.Gyms.GymSectionGradeTests;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>Votes on a boulder's grade in the levels of a gym with grades of its own.</summary>
public sealed class SectionLevelVoteTests
{
    [Theory]
    [InlineData("6B", "5", "6B", false)]
    [InlineData("6B", "6", "6C", true)]
    [InlineData("6B+", "6", "6B+", false)] // in the range of both
    [InlineData("6C", "5", "6C", false)] // the reader saw a hard 5
    [InlineData("6C", "4", "6A", true)]
    public async Task ALevel_AgreesWhenItIsTheBouldersOrHoldsItsGrade_ElseCountsAsItsOwn(string grade, string voted, string counts, bool disputed)
    {
        using var h = new WallTestHarness();
        var (w, _, levels) = await LevelVoteKit.OnAsync(h);
        await SectionBoulderServiceTests.BouldersAs(h, w.Moderator)
            .EditAsync(w.BoulderId, new SectionBoulderInput(grade, "red", LevelId: levels["5"]));
        var climber = await ClimberAsync(h, w, "climber");

        await As(h, climber).CastLevelAsync(w.BoulderId, 1, levels[voted], new GradeSeen(grade));

        var vote = Assert.Single(await LevelVoteKit.VotesAsync(h, w.BoulderId));
        Assert.Equal((counts, levels[voted], grade), (vote.Grade, vote.LevelId!.Value, vote.Against));
        var block = Assert.Single(await As(h, climber).GetAsync(w.BoulderId));
        Assert.Equal((disputed, "5", voted), (block.Disputed, block.Levels!.Set!.Name, block.Levels.Mine!.Name));
        Assert.Equal((voted, 1), Assert.Single(block.Levels.Votes.Select(v => (v.Name, v.Count))));
        Assert.Equal(("4", "6"), (block.Levels.Below!.Name, block.Levels.Above!.Name));
    }

    [Fact]
    public async Task OneLevelHarder_CountsInFull_InAGymWithWideLevels_AndAVoteByGradeAsToday()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await GradeLevelKit.GradeAsync(h, w.BoulderId, "6C");
        var table = GradeLevelKit.LevelsAs(h, w.Moderator);
        await table.SaveNowAsync(
            w.GymId,
            new List<GradeLevelRow> { new(null, "A", "4", "6A", "5"), new(null, "B", "6A+", "7A", "6C"), new(null, "C", "7A+", "8A", "7C") });
        await table.SwitchOnNowAsync(w.GymId, true);
        var hardest = (await table.GetAsync(w.GymId)).Levels.Single(l => l.Name == "C").Id;
        var climber = await ClimberAsync(h, w, "climber");

        await As(h, climber).CastLevelAsync(w.BoulderId, 1, hardest, seen: null);
        var byLevel = Assert.Single(await As(h, climber).GetAsync(w.BoulderId)).Average!.Score;
        await As(h, climber).CastAsync(w.BoulderId, 1, "7C", seen: null);
        var byGrade = Assert.Single(await As(h, climber).GetAsync(w.BoulderId));

        Assert.Equal(DisputedGrade.GetScore("6C", [new FeltGrade("7C", "7C")], false), byLevel);
        Assert.Equal(DisputedGrade.GetScore("6C", ["7A"], false), byGrade.Average!.Score);
        Assert.True(byLevel > byGrade.Average.Score);
        Assert.Null(byGrade.Levels!.Mine);
        Assert.Equal("7C", byGrade.Mine!.Grade);
    }

    [Fact]
    public async Task AChangedTable_TakesTheVotesAndTheDisputeAlong()
    {
        using var h = new WallTestHarness();
        var (w, table, levels) = await LevelVoteKit.OnAsync(h);
        var (agrees, harder, byGrade) = (await ClimberAsync(h, w, "agrees"), await ClimberAsync(h, w, "harder"), await ClimberAsync(h, w, "grade"));
        await As(h, agrees).CastLevelAsync(w.BoulderId, 1, levels["5"], seen: null);
        await As(h, harder).CastLevelAsync(w.BoulderId, 1, levels["7"], seen: null);
        await As(h, byGrade).CastAsync(w.BoulderId, 1, "7A", seen: null);

        await table.SaveNowAsync(w.GymId, await HarderAsync(table, w.GymId));

        var votes = (await LevelVoteKit.VotesAsync(h, w.BoulderId)).ToDictionary(v => v.UserId, v => (v.Grade, v.Against, v.Settled));
        Assert.Equal(("6B+", "6B+", false), votes[agrees.Id]);
        Assert.Equal(("7A+", "6B+", false), votes[harder.Id]);
        Assert.Equal(("7A", "6B+", false), votes[byGrade.Id]);
        Assert.True(Assert.Single(await As(h, harder).GetAsync(w.BoulderId)).Disputed);
        await using var db = h.CreateContext();
        var talk = await db.GradeDiscussions.IgnoreQueryFilters().SingleAsync();
        Assert.Equal("6B+", talk.SetGrade);
        Assert.Null(talk.ResolvedAt);
    }

    [Fact]
    public async Task ANewRangeThatHoldsTheGrade_EndsTheDispute_AlsoOfABoulderWithItsOwnGrade()
    {
        using var h = new WallTestHarness();
        var (w, table, levels) = await LevelVoteKit.OnAsync(h, exact: true);
        await As(h, await ClimberAsync(h, w, "climber")).CastLevelAsync(w.BoulderId, 1, levels["6"], seen: null);
        var rows = await GradeLevelKit.RowsAsync(table, w.GymId);
        rows[5] = rows[5] with { From = "6B" };

        await table.SaveNowAsync(w.GymId, rows);

        Assert.Equal("6B", Assert.Single(await LevelVoteKit.VotesAsync(h, w.BoulderId)).Grade);
        await using var db = h.CreateContext();
        Assert.NotNull((await db.GradeDiscussions.IgnoreQueryFilters().SingleAsync()).ResolvedAt);
    }

    [Fact]
    public async Task WhileTheGradesAreOff_VotesRest_AndFollowTheTableOnceTheyAreOnAgain()
    {
        using var h = new WallTestHarness();
        var (w, table, levels) = await LevelVoteKit.OnAsync(h);
        var climber = await ClimberAsync(h, w, "climber");
        await As(h, climber).CastLevelAsync(w.BoulderId, 1, levels["7"], seen: null);

        await table.SwitchOffAsync(w.GymId);
        await table.SaveNowAsync(w.GymId, await HarderAsync(table, w.GymId));
        var off = Assert.Single(await LevelVoteKit.VotesAsync(h, w.BoulderId));
        var block = Assert.Single(await As(h, climber).GetAsync(w.BoulderId));
        await table.SwitchOnNowAsync(w.GymId, false);
        var on = Assert.Single(await LevelVoteKit.VotesAsync(h, w.BoulderId));

        Assert.Null(block.Levels);
        Assert.Equal(("7A", true), (block.Mine!.Grade, block.Disputed));
        Assert.Equal(("7A", "6B"), (off.Grade, off.Against));
        Assert.Equal(("7A+", "6B+"), (on.Grade, on.Against));
        Assert.True(Assert.Single(await As(h, climber).GetAsync(w.BoulderId)).Disputed);
    }

    [Fact]
    public async Task ALevelNotOffered_IsRefused_AndAVotedOneIsRetired_NotDeleted()
    {
        using var h = new WallTestHarness();
        var (w, table, levels) = await LevelVoteKit.OnAsync(h);
        var (voter, late) = (await ClimberAsync(h, w, "voter"), await ClimberAsync(h, w, "late"));
        await As(h, voter).CastLevelAsync(w.BoulderId, 1, levels["7"], seen: null);

        await table.SaveNowAsync(w.GymId, (await GradeLevelKit.RowsAsync(table, w.GymId)).Where(r => r.Name is not ("1" or "7")).ToList());

        Assert.Equal(["7"], (await table.GetAsync(w.GymId)).Levels.Where(l => l.IsRetired).Select(l => l.Name));
        Assert.Equal("7", Assert.Single(await As(h, voter).GetAsync(w.BoulderId)).Levels!.Mine!.Name);
        foreach (var gone in new[] { levels["1"], levels["7"] })
        {
            var refused = await Assert.ThrowsAsync<UserFacingException>(() => As(h, late).CastLevelAsync(w.BoulderId, 1, gone, seen: null));
            Assert.Equal(GymGradeLevelService.ChangedMessage, refused.Message);
        }
    }

    [Fact]
    public async Task WhoeverAddedABoulder_VotesOnIt_UnlessTheyRunTheGym()
    {
        using var h = new WallTestHarness();
        var (w, _, levels) = await LevelVoteKit.OnAsync(h);
        await DeviceSectionWriteKit.ClimbersAddAsync(h, w);
        var climber = await GymKit.AccountAsync(h, "climber");
        var added = await SectionBoulderServiceTests.BouldersAs(h, climber)
            .AddAsync(w.SectionId, new SectionBoulderInput(null, "red", LevelId: levels["5"]));
        await new ClimberKit(h, climber).Attempts.LogAttemptAsync(added.Id, AttemptType.Send);
        await new ClimberKit(h, w.Moderator).Attempts.LogAttemptAsync(w.BoulderId, AttemptType.Send);

        await As(h, climber).CastLevelAsync(added.Id, 1, levels["6"], seen: null);
        var refused = await Assert.ThrowsAsync<UserFacingException>(() => As(h, w.Moderator).CastLevelAsync(w.BoulderId, 1, levels["6"], seen: null));

        var block = Assert.Single(await As(h, climber).GetAsync(added.Id));
        Assert.Equal((true, true, false), (block.CanVote, block.Disputed, block.CanDecide));
        Assert.Equal(1, Assert.Single(block.Votes).Count);
        Assert.Equal(GradeVoteService.SetterMessage, refused.Message);
        Assert.False(Assert.Single(await As(h, w.Moderator).GetAsync(w.BoulderId)).CanVote);
    }

    [Fact]
    public async Task ThePage_AsksAndCountsInLevels_AndSaysWhatClimbersFind()
    {
        using var h = new WallTestHarness();
        var (w, _, levels) = await LevelVoteKit.OnAsync(h);
        var climber = await ClimberAsync(h, w, "climber");
        var asked = await PageAsync(h, w, climber);

        foreach (var who in new[] { climber, await ClimberAsync(h, w, "anna"), await ClimberAsync(h, w, "ben") })
        {
            await As(h, who).CastLevelAsync(w.BoulderId, 1, levels["6"], seen: null);
        }

        var voted = await PageAsync(h, w, climber);
        var team = await PageAsync(h, w, w.Moderator);

        Assert.Matches(">4</button>[\\s\\S]*<select[\\s\\S]*>8</option>[\\s\\S]*>6</button>", asked);
        Assert.DoesNotContain("climbers find", asked, StringComparison.Ordinal);
        Assert.Contains("Your vote: 6", voted, StringComparison.Ordinal);
        Assert.Contains("Votes: 5 1, the setter&#x27;s grade; 6 3", voted, StringComparison.Ordinal);
        Assert.Contains("climbers find it hard", voted, StringComparison.Ordinal);
        Assert.Matches("your ascent counts as about [^<]+ for points\\.", voted);
        Assert.Contains("Set 6C, stays level 5", team, StringComparison.Ordinal);
        Assert.Contains("Keep 5", team, StringComparison.Ordinal);
    }

    [Fact]
    public async Task SwitchedOnRough_ThoseWhoNamedTheSetGrade_StillAgreeWithTheNewOne()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        await GradeLevelKit.GradeAsync(h, w.BoulderId, "6A+");
        var climbers = new List<User>();
        foreach (var name in new[] { "anna", "ben", "cleo" })
        {
            climbers.Add(await ClimberAsync(h, w, name));
            await As(h, climbers[^1]).CastAsync(w.BoulderId, 1, "6A+", seen: null);
        }

        var table = GradeLevelKit.LevelsAs(h, w.Moderator);
        await table.SaveNowAsync(w.GymId, GradeLevelRules.Eight);
        await table.SwitchOnNowAsync(w.GymId, false);

        var moved = (await GradeLevelKit.BoulderAsync(h, w.BoulderId)).Grade;
        Assert.NotEqual("6A+", moved);
        Assert.All(await LevelVoteKit.VotesAsync(h, w.BoulderId), v => Assert.Equal((moved, moved), (v.Grade, v.Against)));
        Assert.False(Assert.Single(await As(h, climbers[0]).GetAsync(w.BoulderId)).Disputed);
    }

    [Fact]
    public async Task ANewLevelWithTheSameGrade_IsReadIntoTheVotes()
    {
        using var h = new WallTestHarness();
        var (w, _, levels) = await LevelVoteKit.OnAsync(h);
        var boulders = SectionBoulderServiceTests.BouldersAs(h, w.Moderator);
        await boulders.EditAsync(w.BoulderId, new SectionBoulderInput("6B+", "red", LevelId: levels["5"]));
        await As(h, await ClimberAsync(h, w, "climber")).CastLevelAsync(w.BoulderId, 1, levels["7"], seen: null);
        var apart = Assert.Single(await LevelVoteKit.VotesAsync(h, w.BoulderId)).Grade;

        await boulders.EditAsync(w.BoulderId, new SectionBoulderInput("6B+", "red", LevelId: levels["7"]));
        var agreeing = Assert.Single(await LevelVoteKit.VotesAsync(h, w.BoulderId)).Grade;

        Assert.Equal((GradeLevelRules.Eight[6].CountsAs, "6B+"), (apart, agreeing));
    }

    // The table with 5 counting as 6B+ and 7 as 7A+.
    private static async Task<List<GradeLevelRow>> HarderAsync(GymGradeLevelService table, Guid gymId)
    {
        var rows = await GradeLevelKit.RowsAsync(table, gymId);
        rows[4] = rows[4] with { CountsAs = "6B+" };
        rows[6] = rows[6] with { CountsAs = "7A+" };
        return rows;
    }

    private static Task<User> ClimberAsync(WallTestHarness h, SectionWorld w, string name) => LevelVoteKit.ClimberAsync(h, w.BoulderId, name);

    private static async Task<string> PageAsync(WallTestHarness h, SectionWorld w, User who) => (await GymPageKit.RenderAsync<SectionBoulderPage>(
        h, who, $"gyms/{w.GymId}/boulders/{w.BoulderId}", new() { ["GymId"] = w.GymId, ["BoulderId"] = w.BoulderId })).Html;
}
