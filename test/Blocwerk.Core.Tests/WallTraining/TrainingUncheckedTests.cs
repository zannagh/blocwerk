// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.WallTraining;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>The owner's list of holds nobody checked yet.</summary>
public sealed class TrainingUncheckedTests
{
    private static readonly Guid Top = Guid.NewGuid();
    private static readonly Guid Bottom = Guid.NewGuid();
    private static readonly Guid Ignored = Guid.NewGuid();
    private static readonly TrainingLabels Proposal = new() { Holds = [Hold(Bottom, 0.5, 0.8), Hold(Top, 0.5, 0.2), Hold(Ignored, 0.9, 0.9)] };

    [Fact]
    public void UntouchedHolds_AreListedTopToBottom_IgnoredOnesAndEditedOnesAreNot()
    {
        var draft = Proposal with
        {
            Holds = [Hold(Bottom, 0.5, 0.8), Hold(Top, 0.5, 0.2), Hold(Ignored, 0.9, 0.9), Hold(Guid.NewGuid(), 0.1, 0.1)],
            Areas = [new TrainingArea { Id = Guid.NewGuid(), Kind = TrainingAreaKind.Ignore, Reason = TrainingIgnoreReason.Mat, Points = TrainingArea.Box(0.8, 0.8, 1, 1) }],
        };

        Assert.Equal([Top, Bottom], TrainingUnchecked.Of(draft, Proposal, 1000, 1000));
    }

    [Fact]
    public void WhatTheDetectorWasUnsureOf_ComesFirst_AndAHoldSaidToBeRightIsGone()
    {
        var (unsure, right) = (Guid.NewGuid(), Guid.NewGuid());
        var proposal = new TrainingLabels
        {
            Holds = [Hold(Top, 0.5, 0.2), Hold(Bottom, 0.5, 0.8), Hold(unsure, 0.5, 0.9) with { Confidence = 0.3 }, Hold(right, 0.2, 0.1) with { Confidence = 0.3 }],
        };
        var draft = proposal with { Holds = [.. proposal.Holds.Select(h => h.Id == right ? h with { SaidRight = true } : h)] };

        Assert.Equal([unsure, Top, Bottom], TrainingUnchecked.Of(draft, proposal, 1000, 1000));
    }

    [Fact]
    public void WholeImageChecked_LeavesNothingToCheck()
    {
        Assert.Empty(TrainingUnchecked.Of(Proposal with { WholeImageChecked = true }, Proposal, 1000, 1000));
    }

    [Fact]
    public void ACheckedArea_TakesItsHoldsOffTheList()
    {
        var draft = Proposal with
        {
            Areas = [new TrainingArea { Id = Guid.NewGuid(), Kind = TrainingAreaKind.Checked, Points = TrainingArea.Box(0.4, 0.1, 0.6, 0.3) }],
        };

        Assert.DoesNotContain(Top, TrainingUnchecked.Of(draft, Proposal, 1000, 1000));
    }

    private static TrainingHold Hold(Guid id, double x, double y) =>
        new() { Id = id, X = x, Y = y, Radius = 0.02, OutlineSource = HoldOutlineSource.AutoCircle, Confidence = 0.8 };
}
