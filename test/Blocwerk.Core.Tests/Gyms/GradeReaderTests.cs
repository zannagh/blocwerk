// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Gyms.Levels;
using Blocwerk.Web.Components.Pages.Gyms;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>How the grade of a gym's boulder reads: as the gym's level, and as a plain grade beside one.</summary>
public sealed class GradeReaderTests
{
    private static readonly GradeReader ByLevel = new(Font: true);
    private static readonly GradeReader Plain = new(Font: true, SeesLevels: false);

    [Theory]
    [InlineData("6B", false, "5", "~6B")]
    [InlineData("6C", true, "5", "6C")]
    [InlineData("6A/6A+", true, "5", "6A/6A+")]
    public void ALevel_ReadsAsItsName_OrPlainWithATildeWhileItIsRough(string grade, bool exact, string byLevel, string plain)
    {
        var five = Five(exact);

        Assert.Equal((byLevel, plain), (ByLevel.Of(grade, five), Plain.Of(grade, five)));
    }

    [Fact]
    public void TheProfileDecides_AndEverybodyStartsWithTheGymsGrades()
    {
        var person = new User { Identifier = "reader" };
        Assert.Equal(ByLevel, GradeReader.For(person));

        (person.PrefersUsualScaleInGyms, person.PreferFontGrades) = (true, false);
        Assert.Equal(Plain with { Font = false }, GradeReader.For(person));
    }

    [Fact]
    public void AnOpenTop_ReadsPlainAsAtLeast_UntilItHasItsOwnGrade()
    {
        Assert.Equal(("8", "\u2265 7B"), (ByLevel.Of("7B", Eight(false)), Plain.Of("7B", Eight(false))));
        Assert.Equal("7C+", Plain.Of("7C+", Eight(true)));
        Assert.Equal("\u2265 V8", (Plain with { Font = false }).Of("7B", Eight(false)));
        Assert.Equal("Level 8: at least 7B", ByLevel.About(Eight(false)));
    }

    [Fact]
    public void WithoutALevel_TheGradeReadsAsItAlwaysDid_AndNothingIsAdded()
    {
        Assert.All([ByLevel, Plain], reader =>
        {
            Assert.Equal(("6B", "6A/", "6A/6A+"), (reader.Of("6B", null), reader.OnDot("6A/6A+", null, cutsPlain: true), reader.OnDot("6A/6A+", null)));
            Assert.Null(reader.Of(null, null));
            Assert.Null(reader.About(null));
            Assert.Null(reader.Mark("6C", null));
        });
    }

    [Fact]
    public void ThePageSaysTheRange_ToWhoeverReadsPlainGrades_OnlyWhileTheGradeIsRough()
    {
        Assert.Equal("Level 5: 6A+ to 6B+", ByLevel.About(Five(true)));
        Assert.Equal("6A+ to 6B+", Plain.About(Five(false)));
        Assert.Null(Plain.About(Five(true)));
    }

    [Theory]
    [InlineData("6A", "soft")]
    [InlineData("6A/6A+", "soft")]
    [InlineData("6A+", null)]
    [InlineData("6B+", null)]
    [InlineData("6B+/6C", "hard")]
    [InlineData("6C", "hard")]
    public void AGradeOutsideTheRange_IsHardOrSoft(string grade, string? mark)
    {
        Assert.Equal(mark, ByLevel.Mark(grade, Five(true)));
        Assert.Null(ByLevel.Mark(grade, Five(false)));
        Assert.Null(ByLevel.Mark(grade, Eight(true)));
        Assert.Null(Plain.Mark(grade, Five(true)));
    }

    [Theory]
    [InlineData("5", "5")]
    [InlineData("Blue", "Blue")]
    [InlineData("5/6", "5/6")]
    [InlineData("Elephant", "Ele\u2026")]
    [InlineData("\U0001F7E2\U0001F7E2\U0001F7E2\U0001F7E2", "\U0001F7E2\U0001F7E2\U0001F7E2\U0001F7E2")]
    public void ALongName_IsCutOnADotOnly(string name, string onDot)
    {
        var level = Five(false) with { Name = name };

        Assert.Equal((onDot, name), (ByLevel.OnDot("6B", level, cutsPlain: true), ByLevel.Of("6B", level)));
    }

    [Fact]
    public void ADisputedGrade_HasItsBubbleBesideAPlainGrade_NeverBesideALevel()
    {
        var id = Guid.NewGuid();
        var marks = GradeMarks.Of([new GradeDispute(id, 1, "6B", "6C")]);

        Assert.Null(ByLevel.Dispute(marks, "6B", Five(false), id));
        Assert.NotNull(ByLevel.Dispute(marks, "6B", null, id));
        Assert.NotNull(Plain.Dispute(marks, "6B", Five(false), id));
    }

    [Theory]
    [InlineData("6B", false, "6C", "climbers find it hard")]
    [InlineData("6B", false, "6A", "climbers find it soft")]
    [InlineData("6B", false, "6B+", null)]
    [InlineData("6B", false, null, null)]
    [InlineData("6C", true, "6C+", null)] // the gym says so itself
    [InlineData("6C", true, "6A", "climbers find it soft")]
    public void WhatClimbersVoted_IsHardOrSoft_AndSaidToBeTheirs(string grade, bool exact, string? counts, string? mark)
    {
        var votes = new GradeVoteBlock(1, grade, grade, true, [], null, null, null, null, false, false, new GradeAverage(string.Empty, 0, counts));

        Assert.Equal(mark, ByLevel.ClimbersMark(grade, Five(exact), votes));
        Assert.Null(ByLevel.ClimbersMark(grade, Five(exact), null));
        Assert.Null(ByLevel.ClimbersMark(grade, Eight(exact), votes));
        Assert.Null(ByLevel.ClimbersMark(grade, null, votes));
        Assert.Null(Plain.ClimbersMark(grade, Five(exact), votes));
    }

    private static BoulderLevel Five(bool exact) => new(Guid.NewGuid(), "5", "6A+", "6B+", exact);

    private static BoulderLevel Eight(bool exact) => new(Guid.NewGuid(), "8", "7B", null, exact);
}
