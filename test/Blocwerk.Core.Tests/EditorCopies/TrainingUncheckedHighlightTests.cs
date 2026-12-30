// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.WallTraining;
using Blocwerk.Web.Components.Pages.WallTraining;

namespace Blocwerk.Core.Tests.EditorCopies;

/// <summary>The highlight "Not checked yet" of a training photo.</summary>
public sealed class TrainingUncheckedHighlightTests
{
    [Fact]
    public void ItHoldsTheHoldsNotCheckedYet()
    {
        Guid[] holds = [EditorWall.Outline, EditorWall.Foot];

        var highlight = TrainingUncheckedHighlight.Of(holds, Labels(0.9));

        Assert.Equal("unchecked", highlight.Key);
        Assert.Equal("Not checked yet", highlight.Name);
        Assert.Equal(holds, highlight.Chips.Single(c => c.Count > 0).Holds);
        Assert.Equal(2, highlight.Count);
        Assert.False(highlight.IsEmpty);
    }

    [Fact]
    public void WhatTheDetectorWasUnsureOf_IsAskedFirst()
    {
        var highlight = TrainingUncheckedHighlight.Of([EditorWall.Outline, EditorWall.Foot], Labels(0.3));

        Assert.Equal([EditorWall.Outline], highlight.Chips[0].Holds);
        Assert.Equal([EditorWall.Foot], highlight.Chips[1].Holds);
        Assert.Equal([false, true], highlight.Chips.Select(c => c.StartsOff));

        // The last one was answered: the others light up.
        Assert.False(TrainingUncheckedHighlight.Of([EditorWall.Foot], Labels(0.3)).Chips[1].StartsOff);
    }

    [Fact]
    public void WithoutOne_ItSaysEveryHoldWasChecked()
    {
        var highlight = TrainingUncheckedHighlight.Of([], Labels(0.3));

        Assert.True(highlight.IsEmpty);
        Assert.Equal("Every hold was checked", highlight.Nothing);
    }

    private static TrainingLabels Labels(double confidence) => new()
    {
        Holds = [new TrainingHold { Id = EditorWall.Outline, Confidence = confidence }, new TrainingHold { Id = EditorWall.Foot, Confidence = 0.9 }],
    };
}
