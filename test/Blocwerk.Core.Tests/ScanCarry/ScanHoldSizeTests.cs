// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.ScanCarry;

namespace Blocwerk.Core.Tests.ScanCarry;

/// <summary>
/// Both sides of a scan pair are sized alike, by half their outline's larger side; an outline no climbing hold has is an
/// unknown size, which the size rule does not ask about.
/// </summary>
public class ScanHoldSizeTests
{
    [Theory]
    [InlineData(35.6, 40.9, 20.45)]
    [InlineData(300.0, 140.0, 150.0)]
    [InlineData(50.0, 20.0, 25.0)]
    public void APlausibleOutline_GivesHalfItsLargerSide(double width, double height, double half) =>
        Assert.Equal(half, ScanHoldSize.Half(width, height)!.Value, 6);

    // The four old outlines the scan 3 rehearsal asked about for size: merged or misplaced, 177 to 272 mm half.
    [Theory]
    [InlineData(353.9, 134.2)]
    [InlineData(543.4, 211.2)]
    [InlineData(420.0, 133.0)]
    [InlineData(390.0, 126.0)]
    [InlineData(301.0, 200.0)]
    [InlineData(100.0, 30.0)]
    [InlineData(null, 40.0)]
    [InlineData(40.0, 0.0)]
    public void AnOutlineNoHoldHas_OrNone_IsAnUnknownSize(double? width, double? height) =>
        Assert.Null(ScanHoldSize.Half(width, height));

    [Fact]
    public void AnUnknownSize_IsNeverAskedAbout()
    {
        var (oldId, newId) = (Guid.NewGuid(), Guid.NewGuid());
        var old = new Dictionary<Guid, ScanSpot> { [oldId] = new(null, "0", 0, 0, ScanHoldSize.Half(353.9, 134.2)) };
        var now = new Dictionary<Guid, ScanSpot> { [newId] = new(Guid.NewGuid(), "0", 0, 0, 30) };

        Assert.Empty(ScanObjections.Find([new ScanPair(oldId, newId, 0.99, true, 3)], old, now, []));
    }
}
