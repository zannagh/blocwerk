// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Grades;
using Blocwerk.Core.Helpers;
using Blocwerk.Web.Components.Shared;

namespace Blocwerk.Core.Tests.Grades;

public sealed class DisputedGradeLabelTests
{
    [Theory]
    [InlineData("6B+", "6C,6C,6C,6C+", false, "6C")]
    [InlineData("6C", "6B+,6B+,6B+", false, "6B+")]
    [InlineData("6B", "6C,6C", false, "6B+")]
    [InlineData("6B+", "6C", false, null)] // An exact tie: the set grade is the nearer one.
    [InlineData("6B+", "6C", true, "6B+/6C")]
    [InlineData("6B+", "6B+", false, null)]
    [InlineData("V5", "7A,7A", false, "6C+")]
    [InlineData("6B+/6C", "6B+/6C", false, null)] // In between on a wall that no longer allows it.
    [InlineData(null, "6C", false, null)]
    public void TheGradeNearestToThePoints(string? set, string votes, bool inBetween, string? expected) =>
        Assert.Equal(expected, DisputedGradeLabel.CountsAs(set, votes.Split(','), inBetween));

    [Fact]
    public void TheSentences_NeverReadTheBubble()
    {
        Assert.Equal(new GradeMark("6C?", "Grade 6B+, disputed, counts as about 6C for now"), GradeMark.Exact("6B+", "6C"));
        Assert.Equal(new GradeMark("?", "Grade 6B+, disputed, still counts as 6B+"), GradeMark.Exact("6B+", null));
        Assert.Equal(new GradeMark("?", "Grade 6A to 6C, one of its grades is disputed"), GradeMark.OneOfSeveral("6A–6C"));
    }

    [Fact]
    public void ARowOfSeveralGrades_HasOnlyAQuestionMark_AndAnyMemberMarksIt()
    {
        var (head, variant, other) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var marks = GradeMarks.Of([new GradeDispute(variant, 2, "6B", "6C")]);

        Assert.Equal("?", marks.On("6A–6C", head, variantIds: [variant])?.Bubble);
        Assert.Equal("?", marks.On("6A–6C", variant, ["6B"])?.Bubble);
        Assert.Null(marks.On("6A", other));
        Assert.Null(marks.On("6A", variant));
        Assert.Null(marks.On(null, variant, ["6B"]));
        Assert.Equal("6C?", marks.OnLap("6B", variant, 2)?.Bubble);
        Assert.Null(marks.OnLap("6A", variant, 1));
    }

    [Theory]
    [InlineData("6B+", "6B+", "6C", "6C?")]
    [InlineData("V4+", "6B+", "6C", "V5?")]
    [InlineData("V2", "5+", "6A", "?")] // Both read V2.
    [InlineData("5+", "5+", "6A", "6A?")]
    [InlineData("6B+", "V4+", "6C", "6C?")] // Stored on the V scale, shown in Font.
    public void TheBubble_IsInTheScaleOfTheLabelItSitsOn(string shown, string set, string countsAs, string bubble)
    {
        var boulder = Guid.NewGuid();
        var marks = GradeMarks.Of([new GradeDispute(boulder, 1, set, countsAs)]);

        Assert.Equal(bubble, marks.On(shown, boulder)?.Bubble);
    }

    [Theory]
    [InlineData(6000, 0, 0)]
    [InlineData(6170, 0, 0.5)]
    [InlineData(6340, 1, 0)]
    [InlineData(5000, 0, 0)]
    [InlineData(9000, 1, 0)]
    public void TheAverage_StandsBetweenTheColumnsByItsScore(int score, int column, double towards)
    {
        IReadOnlyList<GradeVoteColumn> columns = [new("6A", 1, true, 6000), new("6B", 2, false, 6340)];

        Assert.Equal((column, towards), GradeVoteColumns.Place(columns, score));
    }
}
