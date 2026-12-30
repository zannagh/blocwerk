// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Gyms.Levels;
using Blocwerk.Web.Components.Pages.Gyms;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>What a gym's map is filtered to.</summary>
public sealed class GymMapFilterTests
{
    private static readonly ShownGrades Font = Plain(["7A", "6A", "6C", null, "6A"]);

    [Theory]
    [InlineData("red,blue", null, null, "red", "7A", true)]
    [InlineData("red,blue", null, null, "green", "7A", false)]
    [InlineData("red", null, null, null, "7A", false)]
    [InlineData(null, "6C", null, "red", "6A", false)]
    [InlineData(null, "6C", null, "red", "7A", true)]
    [InlineData(null, null, "6C", "red", "V5", true)]
    [InlineData(null, null, "6C", "red", null, false)]
    [InlineData(null, null, null, null, null, true)]
    public void Matches_ByAnyOfTheColours_AndTheRange(string? colors, string? from, string? to, string? color, string? grade, bool stays) =>
        Assert.Equal(stays, GymMapFilter.Read(colors, from, to, ["red", "blue", "green"], Font).Matches(color, grade, null, null, Font));

    [Fact]
    public void TheRange_IsComparedByWhatTheReaderSees()
    {
        var shown = Plain(["6C", "7A"], font: false);

        Assert.Equal(["V5", "V6"], shown.All);
        Assert.True(shown.Within("6C", null, "V5", "V5"));
        Assert.False(shown.Within("7A", null, "V5", "V5"));
    }

    [Theory]
    [InlineData("6A", "6A", true)]
    [InlineData("6A+", "6A+", true)]
    [InlineData("6A+", null, true)]
    [InlineData(null, "6A", true)]
    [InlineData("6B", null, false)]
    public void AGradeInBetween_IsFoundByBothNeighbours(string? from, string? to, bool stays)
    {
        var shown = Plain(["6A/6A+", "6B"]);

        Assert.Equal(["6A", "6A+", "6B"], shown.All);
        Assert.Equal(stays, shown.Within("6A/6A+", null, from, to));
    }

    [Theory]
    [InlineData("6A/6A+", "6A/")]
    [InlineData("V2/3", "V2/")]
    [InlineData("6A", "6A")]
    [InlineData(null, null)]
    public void ADot_HasRoomForTheEasierHalfOnly(string? grade, string? written) => Assert.Equal(written, GymMapDot.Short(grade));

    [Fact]
    public void OneEndPastTheOther_PullsItAlong()
    {
        var up = GymMapFilter.None.Hardest("6A", Font).Easiest("7A", Font);
        var down = GymMapFilter.None.Easiest("7A", Font).Hardest("6A", Font);

        Assert.Equal(("7A", "7A"), (up.From, up.To));
        Assert.Equal(("6A", "6A"), (down.From, down.To));
    }

    [Fact]
    public void WhatIsNotOffered_IsNotRead()
    {
        var read = GymMapFilter.Read("mauve,red", "9A", "x", ["red"], Font);

        Assert.Equal(["red"], read.Colors);
        Assert.Null(read.From);
        Assert.Null(read.To);
    }

    [Fact]
    public void AStyle_IsReadWhenOffered_Said_AndMatched()
    {
        var dynamic = new SectionTag(BoulderStyle.Dynamic, BoulderHoldType.None);
        var tags = new SectionBoulderTags(BoulderStyle.Dynamic, BoulderHoldType.None, [], []);

        var read = GymMapFilter.Read("red", "6A", null, ["red"], Font, "dynamic", [dynamic]);

        Assert.True(read.IsSet);
        Assert.Equal("Red · 6A and up · Dynamic", read.Words(Font));
        Assert.True(read.Matches("red", "7A", null, tags, Font));
        Assert.False(read.Matches("red", "7A", null, null, Font));
        Assert.Null(GymMapFilter.Read(null, null, null, ["red"], Font, "funky", [dynamic]).Like);
    }

    [Theory]
    [InlineData("6A", null, "Red, Blue · 6A and up")]
    [InlineData(null, "6C", "Red, Blue · up to 6C")]
    [InlineData("6A", "6C", "Red, Blue · 6A to 6C")]
    [InlineData("6C", "6C", "Red, Blue · 6C")]
    [InlineData(null, null, "Red, Blue")]
    public void Words_SayTheFilter(string? from, string? to, string words) =>
        Assert.Equal(words, new GymMapFilter(["red", "blue"], from, to).Words(Font));

    private static ShownGrades Plain(string?[] grades, bool font = true) => new(grades.Select(g => (g, (BoulderLevel?)null)), new GradeReader(font));
}
