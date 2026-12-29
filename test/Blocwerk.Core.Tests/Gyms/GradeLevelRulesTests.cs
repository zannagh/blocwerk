// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Gyms.Levels;
using Blocwerk.Core.Services;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>What a table of a gym's levels may look like, and which level fits a grade.</summary>
public sealed class GradeLevelRulesTests
{
    private static readonly List<GymGradeLevel> Levels = GradeLevelRules.Eight
        .Select((r, i) => new GymGradeLevel { GymId = Guid.Empty, Position = i, Name = r.Name, From = r.From, To = r.To, CountsAs = r.CountsAs })
        .ToList();

    [Theory]
    // 6A lies in 3 (5 to 6A, as 5+) and in 4 (5+ to 6A+, as 6A): the nearer "counts as".
    [InlineData("6A", "4")]
    // 6A+ lies in 4 (as 6A, one step) and in 5 (6A+ to 6B+, as 6B, two steps).
    [InlineData("6A+", "4")]
    [InlineData("6B", "5")]
    [InlineData("6A/6A+", "4")]
    [InlineData("V3", "4")]
    [InlineData("8A", "8")]
    public void AGrade_FitsTheLevelThatCountsNearestAmongThoseHoldingIt(string grade, string level) =>
        Assert.Equal(level, GradeLevelRules.Fit(Levels, grade)!.Name);

    [Fact]
    public void AGradeInAGap_TakesTheNearestCountsAs_OnATieTheEasier()
    {
        List<GymGradeLevel> gapped =
        [
            new() { Position = 0, Name = "easy", From = "4", To = "5", CountsAs = "5" },
            new() { Position = 1, Name = "hard", From = "6A", To = "6B", CountsAs = "6A" },
        ];

        // 5+ is one step from either.
        Assert.Equal("easy", GradeLevelRules.Fit(gapped, "5+")!.Name);
        Assert.Equal("hard", GradeLevelRules.Fit(gapped, "7A")!.Name);
    }

    [Fact]
    public void TheLevelABoulderHas_StaysWhileItsRangeHoldsTheGrade_EvenRetired()
    {
        var third = Levels[2];

        Assert.Equal("3", GradeLevelRules.Fit(Levels, "6A", third.Id)!.Name);
        third.IsRetired = true;
        Assert.Equal("3", GradeLevelRules.Fit(Levels, "6A", third.Id)!.Name);
        Assert.Equal("4", GradeLevelRules.Fit(Levels, "6A")!.Name);
        Assert.Equal("5", GradeLevelRules.Fit(Levels, "6B", third.Id)!.Name);
        third.IsRetired = false;
    }

    [Theory]
    [InlineData("6A+", "6B+", "6B")]
    [InlineData("5", "5+", "5")]
    [InlineData("7B", null, "7B")]
    public void CountsAs_IsOfferedAsTheMiddle_OfTwoTheEasier(string from, string? to, string suggested) =>
        Assert.Equal(suggested, GradeLevelRules.Suggested(from, to));

    [Fact]
    public void ATable_IsChecked()
    {
        static void Refused(string message, params GradeLevelRow[] rows) =>
            Assert.Equal(message, Assert.Throws<UserFacingException>(() => GradeLevelRules.Checked(rows)).Message);
        var one = new GradeLevelRow(null, "1", "5", "6A", "5+");

        Refused(GradeLevelRules.CountMessage);
        Refused(GradeLevelRules.NameMessage, one with { Name = " " });
        Refused(GradeLevelRules.NameMessage, one with { Name = "ninechars" });
        Refused(GradeLevelRules.NameMessage, one, one with { From = "6B", To = "6C", CountsAs = "6B" });
        Refused(GradeLevelRules.GradeMessage, one with { From = "6A/6A+" });
        Refused(GradeLevelRules.GradeMessage, one with { To = "4" });
        Refused(GradeLevelRules.CountsAsMessage, one with { CountsAs = "6B" });
        Refused(GradeLevelRules.CountsAsMessage, one with { CountsAs = "4+" });
        var id = Guid.NewGuid();
        Refused(GymGradeLevelService.ChangedMessage, one with { Id = id }, one with { Id = id, Name = "2", From = "6B", To = "6C", CountsAs = "6B" });
        Refused(GradeLevelRules.OpenMessage, one with { To = null }, one with { Name = "2", From = "6B", To = "6C", CountsAs = "6B" });
        Refused(GradeLevelRules.RisingMessage, one, one with { Name = "2" });
        Refused(GradeLevelRules.RisingMessage, one, one with { Name = "2", From = "5+", CountsAs = "5+" });

        // An open level always counts as its lowest grade.
        Assert.Equal("7B", GradeLevelRules.Checked([new(null, "8", "7B", null, "7C")]).Single().CountsAs);
    }
}
