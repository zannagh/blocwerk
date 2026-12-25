// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Web.Components.Pages.WallTraining;

namespace Blocwerk.Core.Tests.EditorCopies;

/// <summary>The highlight "Not checked yet" of a training photo.</summary>
public sealed class TrainingUncheckedHighlightTests
{
    [Fact]
    public void ItHoldsTheHoldsNotCheckedYet()
    {
        Guid[] holds = [EditorWall.Outline, EditorWall.Foot];

        var highlight = TrainingUncheckedHighlight.Of(holds);

        Assert.Equal("unchecked", highlight.Key);
        Assert.Equal("Not checked yet", highlight.Name);
        Assert.Equal(holds, Assert.Single(highlight.Chips).Holds);
        Assert.Equal(2, highlight.Count);
        Assert.False(highlight.IsEmpty);
    }

    [Fact]
    public void WithoutOne_ItSaysEveryHoldWasChecked()
    {
        var highlight = TrainingUncheckedHighlight.Of([]);

        Assert.True(highlight.IsEmpty);
        Assert.Equal("Every hold was checked", highlight.Nothing);
    }
}
