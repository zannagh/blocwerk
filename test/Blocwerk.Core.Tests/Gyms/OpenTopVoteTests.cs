// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Pages.Gyms;
using static Blocwerk.Core.Tests.Gyms.GymSectionGradeTests;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>Votes on a boulder of a gym's top level that is open: the gym says only "at least 7B".</summary>
public sealed class OpenTopVoteTests
{
    [Fact]
    public async Task OneTwoAndThreeVotes_CountWithoutTheGymsOwn()
    {
        using var h = new WallTestHarness();
        var (w, _) = await OnAsync(h);
        var seen = new List<(int Score, string? CountsAs)>();

        foreach (var (name, grade) in new[] { ("anna", "7C+"), ("ben", "7B"), ("carl", "8C") })
        {
            var climber = await LevelVoteKit.ClimberAsync(h, w.BoulderId, name);
            await As(h, climber).CastAsync(w.BoulderId, 1, grade, seen: null);
            var average = Assert.Single(await As(h, climber).GetAsync(w.BoulderId)).Average!;
            seen.Add((average.Score, average.CountsAs));
        }

        Assert.Equal((Points("7C+"), "7C+"), seen[0]);
        Assert.Equal(Points("7C+", "7B"), seen[1].Score);
        Assert.Equal(Points("7C+", "7B+", "8A+"), seen[2].Score);
        Assert.Equal("7B", (await GradeLevelKit.BoulderAsync(h, w.BoulderId)).Grade);
    }

    [Fact]
    public async Task ATryIsNotEnough_ToVote_NorForAVoteToGoOnCounting()
    {
        using var h = new WallTestHarness();
        var (w, _) = await OnAsync(h);
        var (tried, sent) = (await GymKit.AccountAsync(h, "tried"), await LevelVoteKit.ClimberAsync(h, w.BoulderId, "sent"));
        await new ClimberKit(h, tried).Attempts.LogAttemptAsync(w.BoulderId, AttemptType.Attempt);
        await using (var db = h.CreateContext())
        {
            // As one from before the level was open.
            db.GradeVotes.Add(new GradeVote { BoulderId = w.BoulderId, UserId = tried.Id, Grade = "8A", Against = "7B" });
            await db.SaveChangesAsync();
        }

        var refused = await Assert.ThrowsAsync<UserFacingException>(() => As(h, tried).CastAsync(w.BoulderId, 1, "8A", seen: null));

        Assert.Equal(GradeVoteService.NeedsSendMessage, refused.Message);
        var ofTried = Assert.Single(await As(h, tried).GetAsync(w.BoulderId));
        Assert.False(ofTried.CanVote);
        Assert.False(ofTried.Disputed);
        Assert.Empty(ofTried.Votes);
        Assert.True(Assert.Single(await As(h, sent).GetAsync(w.BoulderId)).CanVote);
    }

    [Theory]
    [InlineData(null)] // keep "at least 7B"
    [InlineData("7C")]
    [InlineData("7B")] // in the form: exactly 7B
    public async Task TheGymEndsIt_ByKeepingOrByAnExactGrade(string? grade)
    {
        using var h = new WallTestHarness();
        var (w, levels) = await OnAsync(h);
        var climber = await LevelVoteKit.ClimberAsync(h, w.BoulderId, "climber");
        await As(h, climber).CastAsync(w.BoulderId, 1, "7C+", seen: null);

        if (grade is null)
        {
            await As(h, w.Moderator).DecideAsync(w.BoulderId, new GradeDecision(null));
        }
        else
        {
            await SectionBoulderServiceTests.BouldersAs(h, w.Moderator)
                .EditAsync(w.BoulderId, new SectionBoulderInput(grade, "red", LevelId: levels["8"]));
        }

        var stored = await GradeLevelKit.BoulderAsync(h, w.BoulderId);
        Assert.Equal((grade ?? "7B", grade is not null), (stored.Grade, stored.GradeIsExact));
        Assert.True(Assert.Single(await LevelVoteKit.VotesAsync(h, w.BoulderId)).Settled);
        Assert.False(Assert.Single(await As(h, climber).GetAsync(w.BoulderId)).Disputed);
    }

    [Fact]
    public async Task ThePage_OffersTheGradesAbove_AndSaysWhatClimbersSay_NeverHard()
    {
        using var h = new WallTestHarness();
        var (w, _) = await OnAsync(h);
        var climber = await LevelVoteKit.ClimberAsync(h, w.BoulderId, "climber");
        var asked = await PageAsync(h, w, climber);

        await As(h, climber).CastAsync(w.BoulderId, 1, "7C+", seen: null);
        var voted = await PageAsync(h, w, climber);
        var team = await PageAsync(h, w, w.Moderator);

        Assert.Matches(">7</button>[\\s\\S]*<select[\\s\\S]*>8</option>[\\s\\S]*>7C\\+</option>", asked);
        Assert.DoesNotContain(">7A</option>", asked, StringComparison.Ordinal);
        Assert.Contains("Level 8: at least 7B, climbers say 7C+", voted, StringComparison.Ordinal);
        Assert.Contains("Votes: 7C+ 1\"", voted, StringComparison.Ordinal);
        Assert.Contains("Your vote: 7C+", voted, StringComparison.Ordinal);
        Assert.DoesNotContain("find it hard", voted, StringComparison.Ordinal);
        Assert.Contains("Set 7C+, stays level 8", team, StringComparison.Ordinal);
        Assert.Matches("Keep (\u2265|&#x2265;) 7B", team);
    }

    private static int Points(params string[] grades) =>
        (int)Math.Round(grades.Average(g => GradeScoring.GetScore(g, isFlash: false)), MidpointRounding.AwayFromZero);

    // The world's boulder in the open level 8, without a grade of its own.
    private static async Task<(SectionWorld World, Dictionary<string, Guid> Levels)> OnAsync(WallTestHarness h)
    {
        var (w, _, levels) = await LevelVoteKit.OnAsync(h);
        await SectionBoulderServiceTests.BouldersAs(h, w.Moderator)
            .EditAsync(w.BoulderId, new SectionBoulderInput(null, "red", LevelId: levels["8"]));
        return (w, levels);
    }

    private static async Task<string> PageAsync(WallTestHarness h, SectionWorld w, User who) => (await GymPageKit.RenderAsync<SectionBoulderPage>(
        h, who, $"gyms/{w.GymId}/boulders/{w.BoulderId}", new() { ["GymId"] = w.GymId, ["BoulderId"] = w.BoulderId }))
        .Html.Replace("&#x2B;", "+", StringComparison.Ordinal);
}
