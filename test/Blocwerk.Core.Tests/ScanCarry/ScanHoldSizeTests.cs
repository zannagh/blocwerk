// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.ScanCarry;

namespace Blocwerk.Core.Tests.ScanCarry;

/// <summary>
/// Both sides of a scan pair are sized alike, by half their outline's larger side. An old outline no climbing hold has is an
/// unknown size, which the size rule does not ask about; a new one is compared whatever its size or shape.
/// </summary>
public class ScanHoldSizeTests
{
    [Theory]
    [InlineData(35.6, 40.9, 20.45)]
    [InlineData(300.0, 140.0, 150.0)]
    [InlineData(240.0, 50.0, 120.0)]
    [InlineData(150.0, 30.0, 75.0)]
    public void AnOldOutline_UpTo150mmHalf_GivesHalfItsLargerSide_HoweverLong(double width, double height, double half) =>
        Assert.Equal(half, ScanHoldSize.Old(width, height)!.Value, 6);

    // The four old outlines the scan 3 rehearsal asked about for size: merged or misplaced, 177 to 272 mm half.
    [Theory]
    [InlineData(353.9, 134.2)]
    [InlineData(543.4, 211.2)]
    [InlineData(420.0, 133.0)]
    [InlineData(390.0, 126.0)]
    [InlineData(301.0, 200.0)]
    [InlineData(null, 40.0)]
    [InlineData(40.0, 0.0)]
    public void AnOldOutlineOver150mmHalf_OrNone_IsAnUnknownSize(double? width, double? height) =>
        Assert.Null(ScanHoldSize.Old(width, height));

    [Theory]
    [InlineData(543.4, 211.2, 271.7)]
    [InlineData(400.0, 50.0, 200.0)]
    [InlineData(60.0, 50.0, 30.0)]
    public void ANewOutline_IsMeasuredByIt_NotByItsCircle_AndNeverCapped(double width, double height, double half) =>
        Assert.Equal(half, ScanHoldSize.New(width, height, () => throw new InvalidOperationException("The circle is not used."))!.Value, 6);

    [Theory]
    [InlineData(null, null)]
    [InlineData(60.0, null)]
    [InlineData(0.0, 50.0)]
    public void ANewHoldWithoutAnOutline_IsMeasuredByItsCircle(double? width, double? height) =>
        Assert.Equal(42.0, ScanHoldSize.New(width, height, () => 42.0));

    [Fact]
    public void AnUnknownOldSize_IsNeverAskedAbout()
    {
        var (oldId, newId) = (Guid.NewGuid(), Guid.NewGuid());
        var old = new Dictionary<Guid, ScanSpot> { [oldId] = new(null, "0", 0, 0, ScanHoldSize.Old(353.9, 134.2)) };
        var now = new Dictionary<Guid, ScanSpot> { [newId] = new(Guid.NewGuid(), "0", 0, 0, 30) };

        Assert.Empty(ScanObjections.Find([new ScanPair(oldId, newId, 0.99, true, 3)], old, now, []));
    }

    [Fact]
    public void ANewOutlineFarBiggerThanTheOldHold_IsAsked()
    {
        // A hold swapped for a volume: the new outline is not capped.
        var (oldId, newId) = (Guid.NewGuid(), Guid.NewGuid());
        var old = new Dictionary<Guid, ScanSpot> { [oldId] = new(null, "0", 0, 0, ScanHoldSize.Old(60, 50)) };
        var now = new Dictionary<Guid, ScanSpot> { [newId] = new(Guid.NewGuid(), "0", 0, 0, ScanHoldSize.New(600, 400, () => null)) };

        Assert.Equal(ScanReason.Size, Assert.Single(ScanObjections.Find([new ScanPair(oldId, newId, 0.99, true, 3)], old, now, [])).Reason);
    }
}
