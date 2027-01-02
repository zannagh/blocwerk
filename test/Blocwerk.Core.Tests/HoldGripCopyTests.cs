// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Detection.Enrichment;
using Blocwerk.Core.Detection.Outlines;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.HoldMoves;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests;

/// <summary>
/// Where a hold's turn, hand and arrow choice go besides the edit itself: a copy, a merge, a split, the same hold on another
/// photo, link reconciliation and a wall update.
/// </summary>
public sealed class HoldGripCopyTests
{
    private static readonly Guid Frame = Guid.NewGuid();

    [Fact]
    public void AClone_CarriesThem()
    {
        var clone = Said(new Hold()).Clone();

        Assert.Equal((40.0, Frame, HoldForHand.Right, true), (clone.TurnDeg, clone.TurnFrameId, clone.ForHand, clone.UseWallArrow));
    }

    [Fact]
    public void AMerge_KeepsTheKeptHolds_AndFillsGaps_TheTurnOnlyWithinOneProduct()
    {
        var product = Guid.NewGuid();
        var kept = new Hold { HoldProductId = product };
        var removed = Said(new Hold { HoldProductId = product });

        HoldMergeRules.MergeFlags(kept, removed);
        Assert.Equal((40.0, Frame, HoldForHand.Right, true), (kept.TurnDeg, kept.TurnFrameId, kept.ForHand, kept.UseWallArrow));

        var other = new Hold { HoldProductId = Guid.NewGuid(), ForHand = HoldForHand.Left };
        HoldMergeRules.MergeFlags(other, removed);
        Assert.Equal((null, HoldForHand.Left), (other.TurnDeg, other.ForHand));
    }

    [Fact]
    public async Task ASplit_GivesTheNewPartThem()
    {
        using var h = new WallTestHarness();
        var s = await HoldDuplicateScenario.CreateAsync(h);
        var hold = await s.AddHoldAsync(0.30, 0.30, 0.04, auto: true, shape: HoldToolSeed.Octagon(0.04));
        await using (var db = h.CreateContext())
        {
            Said((await db.Holds.FindAsync(hold))!);
            await db.SaveChangesAsync();
        }

        var result = await s.MergeSplit().SplitAsync(h.WallId, hold, [new(0.31, 0.20), new(0.31, 0.40)], []);

        var part = (await s.HoldsAsync())[result.OtherHoldId];
        Assert.Equal((40.0, Frame, HoldForHand.Right, true), (part.TurnDeg, part.TurnFrameId, part.ForHand, part.UseWallArrow));
    }

    [Fact]
    public void TheSameHoldOnAnotherPhoto_GetsWhatChanged_TheTurnOnlyWithTheSameProduct()
    {
        var product = Guid.NewGuid();
        var before = new Hold { HoldProductId = product };
        var edited = Said(new Hold { HoldProductId = product });
        var twin = new Hold { HoldProductId = product };
        var stranger = new Hold { HoldProductId = Guid.NewGuid() };
        var none = new Dictionary<Guid, (int, int)>();

        Assert.True(HoldPropertySync.CopyChangedMounting(before, edited, twin, none));
        Assert.Equal((40.0, Frame, HoldForHand.Right, true), (twin.TurnDeg, twin.TurnFrameId, twin.ForHand, twin.UseWallArrow));

        // Only the hand changed: a twin whose product the edit did not touch keeps its own turn.
        var own = new Hold { TurnDeg = 5, ForHand = HoldForHand.Left };
        Assert.True(HoldPropertySync.CopyChangedMounting(new Hold(), new Hold { ForHand = HoldForHand.Both }, own, none));
        Assert.Equal((5.0, HoldForHand.Both), (own.TurnDeg, own.ForHand));

        HoldPropertySync.CopyChangedMounting(before, edited, stranger, none);
        Assert.Null(stranger.TurnDeg);
    }

    [Fact]
    public void LinkReconciliation_TakesOneHand_AndFillsTheTurnOnlyAmongHoldsOfOneProduct()
    {
        var product = Guid.NewGuid();
        var first = Said(new Hold { HoldProductId = product });
        var empty = new Hold { HoldProductId = product };
        var own = new Hold { HoldProductId = product, TurnDeg = 7, ForHand = HoldForHand.Left };
        var report = new HoldSyncReport();

        LinkedHoldSyncRules.Apply([first, empty, own], report);

        Assert.Equal((40.0, Frame, HoldForHand.Right, true), (empty.TurnDeg, empty.TurnFrameId, empty.ForHand, empty.UseWallArrow));
        // The hand is one fact about the hold, as its material is; a turn already set is that photo's own and stays.
        Assert.Equal((7.0, HoldForHand.Right), (own.TurnDeg, own.ForHand));

        var unnamed = new Hold();
        LinkedHoldSyncRules.Apply([new Hold { TurnDeg = 40 }, unnamed], new HoldSyncReport());
        Assert.Null(unnamed.TurnDeg);
    }

    [Theory]
    [InlineData(CarryKind.Carried, 0, 40.0)]
    [InlineData(CarryKind.Carried, 9, 40.0)]
    [InlineData(CarryKind.Carried, 30, null)]
    [InlineData(CarryKind.Changed, 0, null)]
    public async Task AWallUpdate_CarriesThem_DropsTheTurnOfATurnedHold_AndAllOfAChangedOne(
        CarryKind kind, double rotated, double? turn)
    {
        using var h = new WallTestHarness();
        var s = await HoldMovePromoteTests.SeedAsync(h, movedToA: 1000);
        await using (var db = h.CreateContext())
        {
            var old = Said((await db.Holds.FindAsync(s.OldMover))!);
            old.FingerprintJson = new HoldFingerprint { Aspect = 2, OrientationDeg = 20 }.ToJson();
            (await db.Holds.FindAsync(s.NewMover))!.FingerprintJson =
                new HoldFingerprint { Aspect = 2, OrientationDeg = 20 + rotated }.ToJson();
            await db.SaveChangesAsync();
        }

        var confirmation = HoldMovePromoteTests.Confirm(s, kind);
        var plan = await s.Service.PreviewHoldMovesAsync(s.WallId, confirmation);
        await s.Service.PromoteAsync(s.WallId, confirmation with { ExpectedMovesVersion = plan.Version }, s.SessionId);

        await using var read = h.CreateContext();
        var carried = await read.Holds.AsNoTracking().SingleAsync(x => x.Id == s.NewMover);
        var (hand, arrow) = kind == CarryKind.Changed ? (HoldForHand.NotSaid, false) : (HoldForHand.Right, true);
        Assert.Equal((turn, hand, arrow), (carried.TurnDeg, carried.ForHand, carried.UseWallArrow));
        Assert.Equal(turn is null ? null : Frame, carried.TurnFrameId);
    }

    private static Hold Said(Hold hold)
    {
        (hold.TurnDeg, hold.TurnFrameId, hold.ForHand, hold.UseWallArrow) = (40, Frame, HoldForHand.Right, true);
        return hold;
    }
}
