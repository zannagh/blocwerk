// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Helpers;

namespace Blocwerk.Core.Tests.Grades;

/// <summary>
/// Saving a wall's boulder with a grade nobody changed: an edit form switched to the V scale, also an installed app's,
/// sends 6A as "V2", which alone is read as 5+.
/// </summary>
public sealed class UnchangedGradeTests
{
    [Theory]
    [InlineData("V2", "6A", "6A")]
    [InlineData("v2", "6A", "6A")]
    [InlineData("V5", "6C", "6C")]
    [InlineData("6A+", "V3", "V3")]
    [InlineData("V2", "5+/6A", "5+/6A")]
    [InlineData("V3", "6A", "V3")]
    [InlineData("5+", "6A", "5+")]
    [InlineData("6A", "V2", "6A")]
    [InlineData("V3", null, "V3")]
    [InlineData("V3", "project", "V3")]
    [InlineData("project", "6A", "project")]
    [InlineData("", "6A", "")]
    [InlineData(null, "6A", null)]
    public void OnlyALabelThatReadsAsTheStoredGrade_IsThatGrade(string? sent, string? stored, string? kept) =>
        Assert.Equal(kept, GradeScale.KeepStored(sent, stored));

    [Fact]
    public async Task TheSameGradeInTheOtherScale_LeavesTheGradeAndItsOpenVotesAlone()
    {
        using var h = new WallTestHarness();
        var s = await GradeVoteScenario.SeedAsync(h, "6A");
        var climber = await s.ClimberAsync("climber");
        await s.VoteAsync(climber, "6B");

        h.ActingUser = s.Setter;
        await h.BoulderService.ReviseBoulderAsync(s.BoulderId, null, name: "Slab Queen", grade: "V2");

        var saved = await s.BoulderAsync();
        Assert.Equal(("Slab Queen", "6A"), (saved.Name, saved.Grade));
        Assert.True((await s.BlockAsync(climber)).Disputed);
    }

    [Fact]
    public async Task ANewlyPickedGrade_IsSavedAsPicked_AndSettlesTheVotes()
    {
        using var h = new WallTestHarness();
        var s = await GradeVoteScenario.SeedAsync(h, "6A");
        var climber = await s.ClimberAsync("climber");
        await s.VoteAsync(climber, "6B");

        h.ActingUser = s.Setter;
        await h.BoulderService.ReviseBoulderAsync(s.BoulderId, null, grade: "V3");

        Assert.Equal("V3", (await s.BoulderAsync()).Grade);
        Assert.False((await s.BlockAsync(climber)).Disputed);
    }

    [Fact]
    public async Task LapGrades_AreKeptLapByLap()
    {
        using var h = new WallTestHarness();
        var s = await GradeVoteScenario.SeedAsync(h, "5", ["6A", "6C"]);
        var climber = await s.ClimberAsync("climber");
        await s.LogAsync(climber, laps: 2);
        await s.LogAsync(climber, laps: 3);
        await s.VoteAsync(climber, "6B", lap: 2);
        await s.VoteAsync(climber, "7A", lap: 3);

        h.ActingUser = s.Setter;
        await h.BoulderService.ReviseBoulderAsync(s.BoulderId, null, grade: "V1", lapGrades: ["V2", "V5+", "V6"]);

        var saved = await s.BoulderAsync();
        Assert.Equal("5", saved.Grade);
        Assert.Equal(["6A", "V5+", "V6"], saved.LapGrades!);
        Assert.Equal((true, false), ((await s.BlockAsync(climber, lap: 2)).Disputed, (await s.BlockAsync(climber, lap: 3)).Disputed));
    }
}
