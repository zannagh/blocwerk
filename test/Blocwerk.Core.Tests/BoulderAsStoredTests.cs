// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Moderation;
using Blocwerk.Core.Services;

namespace Blocwerk.Core.Tests;

/// <summary>
/// An edit form kept when its page was left right after the save holds what is stored: it is told from an unsaved edit
/// by its content, read as the save reads it.
/// </summary>
public class BoulderAsStoredTests
{
    private static readonly Guid First = Guid.NewGuid();
    private static readonly Guid Second = Guid.NewGuid();
    private static readonly Guid Pia = Guid.NewGuid();
    private static readonly Guid Ben = Guid.NewGuid();

    private static readonly List<BoulderHoldInput> Holds =
        [new(Second, HoldType.Top), new(First, HoldType.Start)];

    [Fact]
    public void WhatWasSaved_IsAsStored_InAnyOrderAndSpelling()
    {
        Assert.True(Same(name: " Crimp ", holds: Holds, setters: [Ben, Pia]));
        Assert.True(Same(holds: null));
    }

    [Fact]
    public void AGradeOnlyShownInTheOtherScale_IsAsStored() => Assert.True(Same(grade: "V2"));

    [Fact]
    public void AnythingElse_IsAnEdit()
    {
        Assert.False(Same(name: "Sloper"));
        Assert.False(Same(grade: "6B"));
        Assert.False(Same(grade: string.Empty));
        Assert.False(Same(noMatch: true));
        Assert.False(Same(rule: "Without the arete"));
        Assert.False(Same(setters: [Pia]));
        Assert.False(Same(holds: [Holds[0]]));
        Assert.False(Same(holds: [Holds[0], new(First, HoldType.Top)]));
        Assert.False(Same(laps: ["6A", "6A"]));
    }

    /// <summary>A save refused these; the kept form is what the setter still has of them.</summary>
    [Fact]
    public void ARuleTheSaveRefuses_IsAnEdit()
    {
        Assert.False(ProhibitedWordList.Current.Allows("slut"));
        Assert.False(Same(rule: "slut"));
        Assert.False(Same(rule: new string('x', Boulder.CustomRuleMaxLength + 1)));
    }

    private static bool Same(
        string name = "Crimp",
        string grade = "6A",
        bool noMatch = false,
        string rule = "",
        List<BoulderHoldInput>? holds = null,
        List<Guid>? setters = null,
        List<string?>? laps = null) =>
        BoulderService.IsAsStored(
            Stored(), holds, name, grade, false, false, string.Empty, noMatch, setters ?? [Pia, Ben], rule,
            BoulderStyle.None, null, laps ?? []);

    private static Boulder Stored() => new()
    {
        Name = "Crimp",
        Grade = "6A",
        KickboardFootholdsOn = false,
        HandsFollowFeet = false,
        BoulderHolds =
        [
            new BoulderHold { HoldId = First, Type = HoldType.Start },
            new BoulderHold { HoldId = Second, Type = HoldType.Top },
        ],
        Setters = [new BoulderSetter { UserId = Pia }, new BoulderSetter { UserId = Ben }],
    };
}
