// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;

namespace Blocwerk.Core.Tests.Refresh;

/// <summary>
/// The same-spot rule: an old hold the matcher found no detection for but whose spot still looks like it is linked to the
/// free detection on its spot, or kept without a question when nothing lies there; a detection another old hold took is
/// never used twice.
/// </summary>
public class SameSpotRuleTests
{
    private static readonly LookPanel Panel = new(Guid.NewGuid(), 0, 0, [], [], [], []);
    private readonly Guid hold = Guid.NewGuid();
    private readonly Guid detection = Guid.NewGuid();
    private readonly LookOutcome looks = new();
    private readonly List<CarryoverProposal> carryover = [];
    private readonly List<Guid> removed = [];
    private readonly List<Guid> newCentre = [];
    private readonly HashSet<Guid> dropped = [];
    private readonly HashSet<Guid> asked = [];

    [Fact]
    public void AFreeDetectionWithinTheRadius_IsTheHold()
    {
        Spot(hold, 0.9, detection, 8, 12);

        var outcome = Apply();

        // Marked as the rule's link: its 0.9 is the spot score, not matcher certainty.
        Assert.Equal([new CarryoverProposal(hold, detection, 0.9, 8, SameSpot: true)], outcome.Linked);
        Assert.Empty(outcome.Seen);
        Assert.Contains(new CarryoverProposal(hold, detection, 0.9, 8, SameSpot: true), carryover);
        Assert.Empty(removed);
        Assert.Empty(newCentre);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void NoDetectionWithinTheRadius_TheHoldIsSeenAtItsSpot(bool anyDetection)
    {
        Spot(hold, 0.85, anyDetection ? detection : null, 30, 12);

        var outcome = Apply();

        Assert.Equal([hold], outcome.Seen);
        Assert.Empty(outcome.Linked);
        Assert.Equal([hold], removed);
    }

    [Fact]
    public void ADetectionAnotherOldHoldTook_IsNotUsedTwice_AndTheHoldStaysAsked()
    {
        carryover.Add(new CarryoverProposal(Guid.NewGuid(), detection, 0.95, 2));
        Spot(hold, 0.9, detection, 5, 12);

        var outcome = Apply();

        Assert.Empty(outcome.Linked);
        Assert.Empty(outcome.Seen);
        Assert.Equal([hold], removed);
    }

    [Fact]
    public void ADetectionTheTriageDroppedOrOffered_IsLeftToIt_AndTheHoldStaysAsked()
    {
        dropped.Add(detection);
        Spot(hold, 0.9, detection, 5, 12);

        var outcome = Apply();

        Assert.Equal((0, 0), (outcome.Linked.Count, outcome.Seen.Count));
        Assert.Equal([hold], removed);
    }

    [Fact]
    public void AHoldTheTriageAsksAbout_IsNeverAlsoSeenOrLinked()
    {
        // The triage offered another detection (not the nearest) for it: one reason per hold.
        asked.Add(hold);
        Spot(hold, 0.95, null, 0, 12);

        var outcome = Apply();

        Assert.Equal((0, 0), (outcome.Linked.Count, outcome.Seen.Count));
        Assert.Equal([hold], removed);
    }

    [Fact]
    public void TwoHoldsOnOneFreeDetection_TheBetterSpotGetsIt_TheOtherStaysAsked()
    {
        var second = Guid.NewGuid();
        Spot(hold, 0.82, detection, 5, 12);
        Spot(second, 0.95, detection, 6, 12);

        var outcome = Apply();

        Assert.Equal(second, Assert.Single(outcome.Linked).OldHoldId);
        Assert.Equal([hold], removed);
    }

    [Theory]
    [InlineData(0.79)]
    [InlineData(null)]
    public void ASpotThatLooksOnlyLikelyTheSame_OrWasNotMeasured_IsLeftAlone(double? score)
    {
        Spot(hold, score, detection, 5, 12);

        var outcome = Apply();

        Assert.Equal((0, 0), (outcome.Linked.Count, outcome.Seen.Count));
        Assert.Equal([hold], removed);
    }

    [Fact]
    public void AReplacedPair_OrAHoldWithAPair_IsLeftAlone()
    {
        var paired = Guid.NewGuid();
        carryover.Add(new CarryoverProposal(paired, Guid.NewGuid(), 0.9, 2));
        looks.Pairs.Add(new JudgedPair(new CarryoverProposal(hold, Guid.NewGuid(), 0.6, 9), Panel, 0.1, 10, 10, false) { Look = HoldLook.Replaced });
        Spot(hold, 0.9, null, 0, 12);
        looks.Spots.Add(new JudgedSpot(paired, Panel, 0.9, 12));
        removed.Add(paired);

        var outcome = Apply();

        Assert.Equal((0, 0), (outcome.Linked.Count, outcome.Seen.Count));
    }

    private void Spot(Guid old, double? score, Guid? nearest, double distance, double radius)
    {
        looks.Spots.Add(new JudgedSpot(old, Panel, score, radius));
        if (nearest is { } id)
        {
            looks.Nearest.Add(new NearestDetection(old, id, distance, radius));
        }

        removed.Add(old);
        if (nearest is { } detected && !newCentre.Contains(detected))
        {
            newCentre.Add(detected);
        }
    }

    private SameSpotOutcome Apply() => SameSpotRule.Apply(looks, carryover, removed, newCentre, dropped, asked);
}
