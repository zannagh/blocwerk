// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.HoldMoves;

namespace Blocwerk.Core.Tests;

/// <summary>Which kind of change a hold is: one at most, and a verdict "not changed" ends moved and changed.</summary>
public sealed class HoldChangesTests
{
    [Theory]
    [InlineData(false, false, false, null, null)]
    [InlineData(false, false, true, null, HoldChangeKind.Changed)]
    [InlineData(false, false, true, HoldMoveOutcome.Kept, HoldChangeKind.Moved)]
    [InlineData(false, false, true, HoldMoveOutcome.Removed, HoldChangeKind.Moved)]
    [InlineData(false, false, true, HoldMoveOutcome.Possible, HoldChangeKind.Moved)]
    [InlineData(false, false, false, HoldMoveOutcome.Kept, null)] // somebody said "not changed"
    [InlineData(false, false, true, HoldMoveOutcome.Suspected, HoldChangeKind.Changed)] // nobody confirmed the move
    [InlineData(false, false, false, HoldMoveOutcome.Suspected, null)]
    [InlineData(false, false, true, HoldMoveOutcome.Stayed, HoldChangeKind.Changed)]
    [InlineData(false, true, true, null, HoldChangeKind.New)] // every fresh detection is marked
    [InlineData(true, false, true, HoldMoveOutcome.Kept, HoldChangeKind.NotFound)]
    [InlineData(true, false, false, null, HoldChangeKind.NotFound)]
    public void AHoldIsOfOneKind(bool kept, bool isNew, bool needsReview, HoldMoveOutcome? outcome, HoldChangeKind? expected)
    {
        var hold = new Hold { NeedsReview = needsReview, KeptUnconfirmedGeneration = kept ? 3 : null };

        Assert.Equal(expected, HoldChanges.KindOf(hold, isNew, outcome is { } o ? new CarriedMove(60, null, o) : null));
    }

    [Theory]
    [InlineData(60, null, "Moved 6 cm")]
    [InlineData(60, 90.0, "Moved 6 cm and turned 90°")]
    [InlineData(10, 90.0, "Turned 90°")]
    public void AMove_IsSaidWithItsSize(double mm, double? turned, string expected) =>
        Assert.Equal(expected, HoldChanges.Describe(HoldChangeKind.Moved, new CarriedMove(mm, turned, HoldMoveOutcome.Kept)));

    [Fact]
    public void APossibleMove_IsNotToldAsAFact() =>
        Assert.Equal("Possibly moved about 30 cm", HoldChanges.Describe(HoldChangeKind.Moved, new CarriedMove(300, 90, HoldMoveOutcome.Possible)));
}
