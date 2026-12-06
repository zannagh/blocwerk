// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.ScanCarry;

namespace Blocwerk.Core.Tests.ScanCarry;

/// <summary>
/// Chalk fades a hold toward grey: the scan check's colour rule does not take that for another hold when the matcher is sure
/// and the look check agrees, but a change of hue, or of a hold that had no hue, still counts.
/// </summary>
public class ScanChalkTests
{
    private static readonly (double A, double B) Orange = (30, 60);

    [Fact]
    public void AFadeTowardGrey_CostsNothing_AChangeOfHueCountsInFull()
    {
        Assert.Equal(0, ScanChalk.Distance((-15, -30), Orange), 6);
        Assert.Equal(Math.Sqrt(4500), ScanChalk.Distance((-60, 30), Orange), 6);
        Assert.Equal(Math.Sqrt(500), ScanChalk.Distance((10, 20), Orange), 6);
    }

    [Fact]
    public void AHueFlipThroughGrey_IsNoFade_AndStaysAnObjection()
    {
        // Orange (30, 60) to blue (-10, -40): the move toward grey ends at grey, the rest past it counts.
        var distance = ScanChalk.Distance((-40, -100), Orange);

        Assert.True(distance > ScanObjections.MaxColour, $"{distance}");
        var pair = new ScanPair(Guid.NewGuid(), Guid.NewGuid(), 0.97, true, Colour: Math.Sqrt(11600), ChalkColour: distance, LookAgrees: true);
        Assert.Equal(ScanReason.Colour, Assert.Single(ScanObjections.Find([pair], new Dictionary<Guid, ScanSpot>(), new Dictionary<Guid, ScanSpot>(), [])).Reason);
    }

    [Fact]
    public void ASameSpotLink_WithAClearColourChange_IsAsked_WithoutTheChalkLift()
    {
        // Its 0.95 is a spot score, not matcher certainty: a fade that a sure matcher pick would be forgiven still counts.
        var pair = new ScanPair(Guid.NewGuid(), Guid.NewGuid(), 0.95, true, Colour: 40, ChalkColour: 5, LookAgrees: true, SameSpot: true);

        Assert.False(ScanChalk.Tolerates(pair));
        Assert.Equal(ScanReason.Colour, Assert.Single(ScanObjections.Find([pair], new Dictionary<Guid, ScanSpot>(), new Dictionary<Guid, ScanSpot>(), [])).Reason);
    }

    [Fact]
    public void ASameSpotLink_IsNeverPhotoUnsure_AndStandsWithoutAColourChange()
    {
        var pair = new ScanPair(Guid.NewGuid(), Guid.NewGuid(), 0.3, true, Colour: 10, ChalkColour: 10, SameSpot: true);

        Assert.Empty(ScanObjections.Find([pair], new Dictionary<Guid, ScanSpot>(), new Dictionary<Guid, ScanSpot>(), []));
    }

    [Fact]
    public void AFadeAllTheWayToGrey_CostsNothing()
    {
        Assert.Equal(0, ScanChalk.Distance((-30, -60), Orange), 6);
    }

    [Fact]
    public void AnOldColourWithoutHue_IsMeasuredPlainly()
    {
        Assert.Equal(5, ScanChalk.Distance((3, 4), (1, 1)), 6);
    }

    [Theory]
    [InlineData(0.95, true, true, 12.0, false)]
    [InlineData(0.85, true, true, 12.0, true)]
    [InlineData(0.95, false, true, 12.0, true)]
    [InlineData(0.95, true, false, 12.0, true)]
    [InlineData(0.95, true, true, 31.0, true)]
    public void AColourObjection_IsLiftedOnlyForASurePairTheLookCheckAgreesWith(double confidence, bool sure, bool lookAgrees, double chalk, bool asked)
    {
        var old = new Dictionary<Guid, ScanSpot>();
        var now = new Dictionary<Guid, ScanSpot>();
        var pair = new ScanPair(Guid.NewGuid(), Guid.NewGuid(), confidence, sure, Colour: 34, ChalkColour: chalk, LookAgrees: lookAgrees);

        var found = ScanObjections.Find([pair], old, now, []);

        // An unsure pick is asked by the PhotoUnsure rule before colour is looked at; every other case here by Colour.
        Assert.Equal(asked, found.Count == 1);
        Assert.Equal(asked ? (sure ? ScanReason.Colour : ScanReason.PhotoUnsure) : (ScanReason?)null, found.SingleOrDefault()?.Reason);
    }
}
