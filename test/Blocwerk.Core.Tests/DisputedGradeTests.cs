// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Helpers;

namespace Blocwerk.Core.Tests;

/// <summary>The points of a disputed grade: the average of the votes and the set grade, no vote counting too far away.</summary>
public sealed class DisputedGradeTests
{
    [Theory]
    [InlineData("6B+", "6C", 6585)]
    [InlineData("6B", "6B+ 6B+ 6B", 6415)]
    [InlineData("6A", "7A", 6165)] // counts as 6B
    [InlineData("6A", "9A 9A 9A 9A 9A 9A 9A 9A 9A 9A", 6300)] // together no further than 6B either
    [InlineData("6A", "4", 5500)] // counts as 5
    [InlineData("2", "2+", 2250)] // the ends of the ladder
    [InlineData("3", "2", 2500)]
    [InlineData("2+", "2", 2250)]
    [InlineData("8C+", "9A", 8915)]
    [InlineData("9A", "8C+ 9A", 8943)]
    [InlineData("V4-", "V4+", 6415)]
    [InlineData("V4-", "6B", 6330)] // the same grade in the other scale
    [InlineData("6B", "", 6330)]
    [InlineData("6B", "hard 6B+", 6415)] // no known grade: not a vote
    public void ThePoints_AreTheAverageOfAllVotes_AndTheSetGrade(string set, string votes, int points)
    {
        var given = votes.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal(points, DisputedGrade.GetScore(set, given, isFlash: false));
        Assert.Equal(points + GradeScoring.FlashBonus, DisputedGrade.GetScore(set, given, isFlash: true));
    }

    [Theory]
    [InlineData("7C", null, "7A")] // two grades, as by grade
    [InlineData("7C", "7C", "7C")] // the next level is further away
    [InlineData("8A", "7C", "7C")] // and no further than that one
    [InlineData("7C", "6C+", "7A")] // the next level is nearer
    [InlineData("4", "5", "5")]
    public void AVoteInALevel_CountsAsFarAsTheNextLevel(string felt, string? reach, string counts) => Assert.Equal(
        (GradeScoring.GetScore("6C", isFlash: false) + GradeScoring.GetScore(counts, isFlash: false)) / 2,
        DisputedGrade.GetScore("6C", [new FeltGrade(felt, reach)], isFlash: false));

    [Theory]
    [InlineData("", "7B")]
    [InlineData("7C+", "7C+")] // more than two grades up, and the gym's own is no vote
    [InlineData("7C+ 7B", "7C+ 7B")]
    [InlineData("8C 7B", "8C 7B")] // two votes hold nobody
    [InlineData("6A", "7B")] // none below
    [InlineData("8C 7B 7C", "8A 7B 7C")] // from three on, two grades from the middle one
    [InlineData("8C 8A 8A 6A", "8B 8A 8A 7C")] // of two middles the easier; nonsense from below as well
    public void AtAnOpenTop_TheVotesAloneCount(string votes, string counted)
    {
        var points = (int)Math.Round(
            counted.Split(' ').Average(g => GradeScoring.GetScore(g, isFlash: false)), MidpointRounding.AwayFromZero);
        var given = votes.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        Assert.Equal(points, DisputedGrade.GetOpenTopScore("7B", given, isFlash: false));
        Assert.Equal(points + GradeScoring.FlashBonus, DisputedGrade.GetOpenTopScore("7B", given, isFlash: true));
        Assert.Equal(0, DisputedGrade.GetOpenTopScore(null, given, isFlash: false));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("hard")]
    public void WithoutASetGrade_ThereAreNoPoints(string? set) => Assert.Equal(0, DisputedGrade.GetScore(set, ["6B", "6C"], isFlash: true));
}
