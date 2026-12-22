// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Helpers;

namespace Blocwerk.Core.Tests;

/// <summary>
/// The grades between two neighbours ("6B+/6C", on the V scale "V4+/5"): points, both scales, the steps up and down, and
/// the grade filter. The V scale has one name for 5+ and 6A, V2, which every step and every picked label has to respect.
/// </summary>
public sealed class InBetweenGradesTests
{
    [Fact]
    public void EveryPairOfNeighbours_HasOne_ScoringTheirMean_WhicheverScaleItIsWrittenIn()
    {
        for (var i = 1; i < GradeScale.Grades.Length; i++)
        {
            var (lower, upper) = (GradeScale.Grades[i - 1].Font, GradeScale.Grades[i].Font);
            var between = $"{lower}/{upper}";
            var mean = (GradeScoring.GetScore(lower, false) + GradeScoring.GetScore(upper, false)) / 2;

            Assert.Equal((lower, upper), InBetweenGrades.Neighbours(between));
            Assert.Equal(mean, GradeScoring.GetScore(between, false));
            Assert.Equal(mean + GradeScoring.FlashBonus, GradeScoring.GetScore(between, true));
            if (GradeScale.ToV(between) is { } v && v != "V2")
            {
                Assert.Equal(between, GradeScale.ToFont(v));
                Assert.Equal(mean, GradeScoring.GetScore(v, false));
            }
        }
    }

    [Theory]
    [InlineData("6B+/6C", "V4+/5")]
    [InlineData("6B/6B+", "V4-/4+")]
    [InlineData("3/3+", "VB/0-")]
    [InlineData("6A/6A+", "V2/3")]
    [InlineData("5+/6A", "V2")]
    public void OnTheVScale_ItNamesBothNeighbours_OrTheOneTheyShare(string font, string v)
    {
        Assert.Equal(v, GradeScale.Display(font, useFont: false));
        Assert.Equal((true, false), (GradeScale.IsFont(font), GradeScale.IsFont(v)));
    }

    [Theory]
    [InlineData("6B+/6C+")]
    [InlineData("6C/6B+")]
    [InlineData("V4/5")]
    [InlineData("6B+")]
    [InlineData("")]
    [InlineData(null)]
    public void AnythingElse_IsNone(string? grade) => Assert.False(InBetweenGrades.Is(grade));

    [Fact]
    public void TheWholeScalesAndTheProgression_StayWhole()
    {
        Assert.DoesNotContain(GradeScale.FontGrades.Concat(GradeScale.VGrades).Concat(GradeScoring.AllScores.Keys), InBetweenGrades.Is);
        Assert.False(InBetweenGrades.Is(GradeScoring.ScoreToGrade(GradeScoring.GetScore("6B+/6C", false))));
    }

    [Theory]
    [InlineData("6B+", true, false, "6B", "6C")]
    [InlineData("6B+", true, true, "6B/6B+", "6B+/6C")]
    [InlineData("6B+/6C", true, true, "6B+", "6C")]
    [InlineData("6B+/6C", true, false, "6B+", "6C")]
    [InlineData("V4+/5", true, false, "6B+", "6C")]
    [InlineData("6A", true, false, "5+", "6A+")]
    [InlineData("6A", false, false, "5", "6A+")]
    [InlineData("5+", false, false, "5", "6A+")]
    [InlineData("6A", false, true, "5/5+", "6A/6A+")]
    [InlineData("5+/6A", false, false, "5", "6A+")]
    [InlineData("3", true, true, null, "3/3+")]
    [InlineData("8C", true, false, "8B+", null)]
    [InlineData("nonsense", true, true, null, null)]
    public void AStep_GoesToTheNextGradeTheViewerCanTellApart(string grade, bool useFont, bool inBetween, string? below, string? above)
    {
        Assert.Equal(below, GradeScale.Below(grade, useFont, inBetween));
        Assert.Equal(above, GradeScale.Above(grade, useFont, inBetween));
    }

    [Theory]
    [InlineData("V2", "6A", "6A")]
    [InlineData("V2", "5+", "5+")]
    [InlineData("V2", "5+/6A", "5+/6A")]
    [InlineData("V2", "7A", "5+")]
    [InlineData("V2", null, "5+")]
    [InlineData("V4+/5", "6A", "6B+/6C")]
    [InlineData("6C", "6A", "6C")]
    [InlineData("nonsense", "6A", null)]
    public void APickedLabel_MeansTheGradeItReadsAs(string label, string? near, string? grade) =>
        Assert.Equal(grade, GradeScale.FromLabel(label, near));

    [Theory]
    [InlineData(null, "6B+", true)]
    [InlineData("6C", null, true)]
    [InlineData("6B+", "6B+", true)]
    [InlineData("6C", "6C", true)]
    [InlineData(null, "6B", false)]
    [InlineData("6C+", null, false)]
    public void AFilterForEitherNeighbour_FindsIt(string? min, string? max, bool found)
    {
        var id = Guid.NewGuid();
        foreach (var grade in new[] { "6B+/6C", "V4+/5" })
        {
            var member = new BoulderFamilyMember(id, null, "Between", grade, false, false);
            var row = BoulderFamilies.Rows([member])[id];

            Assert.Equal(found, BoulderFamilies.MatchesGradeRange(row, BoulderFamilies.LowestOf(min), BoulderFamilies.HighestOf(max)));
        }
    }

    [Theory]
    [InlineData("6B+/6C", "6B+")]
    [InlineData("V4+/5", "V4+")]
    [InlineData("V2/3", "V2")]
    [InlineData("6C", "6C")]
    [InlineData("Project", "Project")]
    [InlineData(null, null)]
    public void Lowered_IsTheEasierNeighbour_InTheSameScale(string? grade, string? lowered) =>
        Assert.Equal(lowered, InBetweenGrades.Lowered(grade));

    /// <summary>What a picker offers: the half steps only where the wall allows them, every grade once, easiest first.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Offered_HasTheHalfStepsOnlyWhenAllowed(bool font)
    {
        var whole = GradeScale.Offered(font, false);
        var all = GradeScale.Offered(font, true);

        Assert.DoesNotContain(whole, InBetweenGrades.Is);
        Assert.Equal(whole, all.Where(g => !InBetweenGrades.Is(g)));
        Assert.Contains(font ? "6B+/6C" : "V4+/5", all);
        Assert.Equal(all.Distinct(), all);
        Assert.Equal(all.OrderBy(g => GradeScoring.GetScore(g, false)), all);
    }

    /// <summary>V2 is 5+ and 6A: a filter up to V2 finds both and what lies above them up to V3, one from V2 starts at 5+.</summary>
    [Theory]
    [InlineData("6A", null, "V2", true)]
    [InlineData("6A/6A+", null, "V2", true)]
    [InlineData("V2/3", null, "V2", true)]
    [InlineData("6A+", null, "V2", false)]
    [InlineData("6A", null, "5+", false)]
    [InlineData("5+", "V2", null, true)]
    [InlineData("5/5+", "V2", null, true)]
    [InlineData("5", "V2", null, false)]
    [InlineData("V4+/5", "V5", "V5", true)]
    public void AFilterInVGrades_FindsWhatTheReaderSeesInIt(string grade, string? min, string? max, bool found)
    {
        var id = Guid.NewGuid();
        var row = BoulderFamilies.Rows([new BoulderFamilyMember(id, null, "Boulder", grade, false, false)])[id];

        Assert.Equal(found, BoulderFamilies.MatchesGradeRange(row, BoulderFamilies.LowestOf(min), BoulderFamilies.HighestOf(max)));
    }
}
