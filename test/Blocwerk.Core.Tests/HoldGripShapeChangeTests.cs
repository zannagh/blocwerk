// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Detection.Outlines;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;

namespace Blocwerk.Core.Tests;

/// <summary>
/// A turn is of one shape: a hold that gets another product or set hold, from its twin, from linking or from a merge,
/// does not keep it. The hand and the arrow choice are of the mounted hold and stay.
/// </summary>
public sealed class HoldGripShapeChangeTests
{
    private static readonly Guid P = Guid.NewGuid();
    private static readonly Guid Q = Guid.NewGuid();
    private static readonly Guid First = Guid.NewGuid();
    private static readonly Guid Second = Guid.NewGuid();
    private static readonly Dictionary<Guid, (int, int)> NoSizes = [];

    [Fact]
    public void ATwinThatGetsAnotherProduct_LosesItsTurn_AlsoWhenTheEditedHoldHadNone()
    {
        var twin = Turned(P);

        Assert.True(HoldPropertySync.CopyChangedMounting(Of(P), Of(Q), twin, NoSizes));

        Assert.Equal((Q, null, HoldForHand.Left, true), (twin.HoldProductId, twin.TurnDeg, twin.ForHand, twin.UseWallArrow));
        Assert.Null(twin.TurnFrameId);
    }

    [Fact]
    public void ATwinThatGetsAnotherProduct_TakesTheTurnSaidWithIt_AlsoWhenItIsTheOldNumber()
    {
        var before = Of(P);
        before.TurnDeg = 30;
        var edited = Of(Q);
        edited.TurnDeg = 30;
        var twin = Turned(P);

        HoldPropertySync.CopyChangedMounting(before, edited, twin, NoSizes);

        Assert.Equal(30, twin.TurnDeg);
    }

    [Fact]
    public void ATwinThatGetsAnotherSetHold_LosesItsTurn()
    {
        var twin = Turned(P, First);

        HoldPropertySync.CopyChangedMounting(Of(P, First), Of(P, Second), twin, NoSizes);

        Assert.Equal((Second, null, HoldForHand.Left), (twin.SetMemberId, twin.TurnDeg, twin.ForHand));

        var (before, edited) = (Of(P, First), Of(P, First));
        edited.TurnDeg = 30;
        var other = Turned(P, Second);
        HoldPropertySync.CopyChangedMounting(before, edited, other, NoSizes);
        Assert.Equal(90, other.TurnDeg);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Linking_DropsTheTurnOfAReplacedShape_AndDoesNotSpreadIt(bool otherSetHold)
    {
        var (winner, old, new_) = otherSetHold
            ? (Of(P, Second), Turned(P, First), Of(P))
            : (Of(Q), Turned(P), Of(Q));

        LinkedHoldSyncRules.Apply([winner, old, new_], new HoldSyncReport());

        Assert.All(new[] { winner, old, new_ }, h => Assert.Null(h.TurnDeg));
        Assert.Equal((HoldForHand.Left, true), (old.ForHand, old.UseWallArrow));
    }

    [Fact]
    public void Linking_FillsNoTurnAcrossSetHolds_AlsoFromOneItMayNotWrite()
    {
        var reference = Turned(P, First);
        var other = Of(P, Second);

        LinkedHoldSyncRules.Apply([other, reference], new HoldSyncReport(), readOnly: new HashSet<Guid> { reference.Id });

        Assert.Null(other.TurnDeg);
    }

    [Theory]
    [InlineData(40.0)]
    [InlineData(null)]
    public void AMergeThatGivesTheKeptHoldItsProduct_GivesItThatShapesTurn(double? removedTurn)
    {
        var kept = new Hold { Id = Guid.NewGuid(), TurnDeg = 5 };
        var removed = Of(Q);
        removed.TurnDeg = removedTurn;

        HoldMergeRules.MergeFlags(kept, removed);

        Assert.Equal((Q, removedTurn), (kept.HoldProductId, kept.TurnDeg));
    }

    [Fact]
    public void AMerge_TakesNoTurnOfAnotherSetHold()
    {
        var kept = Of(P, First);

        HoldMergeRules.MergeFlags(kept, Turned(P, Second));

        Assert.Equal((First, null), (kept.SetMemberId, kept.TurnDeg));
    }

    private static Hold Of(Guid product, Guid? member = null) => new() { Id = Guid.NewGuid(), HoldProductId = product, SetMemberId = member };

    private static Hold Turned(Guid product, Guid? member = null)
    {
        var hold = Of(product, member);
        (hold.TurnDeg, hold.TurnFrameId, hold.ForHand, hold.UseWallArrow) = (90, Guid.NewGuid(), HoldForHand.Left, true);
        return hold;
    }
}
