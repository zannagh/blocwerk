// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.ScanCarry;

namespace Blocwerk.Core.Tests.ScanCarry;

/// <summary>A scan panel's picture to the wall and back, from its detections alone.</summary>
public class ScanPanelMapTests
{
    [Fact]
    public void APerspectivePicture_IsMappedBothWays()
    {
        var map = new ScanPanelMap(Points());

        var spot = map.ToImage("0", 900, 700)!.Value;

        var expected = Picture(900, 700);
        Assert.Equal(expected.X, spot.X, 4);
        Assert.Equal(expected.Y, spot.Y, 4);
        Assert.Null(map.ToImage("0", 90000, 700));
        Assert.Null(map.ToImage("1", 900, 700));
        Assert.InRange(map.HalfMm("0", expected.X, expected.Y, 0.01, 1000, 500)!.Value, 5, 60);
    }

    [Fact]
    public void TooFewDetections_GiveNoMap() => Assert.Null(new ScanPanelMap(Points().Take(5)).ToImage("0", 900, 700));

    private static (double X, double Y) Picture(double a, double b)
    {
        var w = 1 + (a * 0.0001);
        return (((a * 0.0004) + 0.1) / w, (0.9 - (b * 0.0005)) / w);
    }

    private static IEnumerable<(double X, double Y, string Facet, double A, double B)> Points() =>
        Enumerable.Range(0, 12).Select(i =>
        {
            var (a, b) = ((i % 4) * 400.0, (i / 4) * 400.0 + ((i % 3) * 30));
            var (x, y) = Picture(a, b);
            return (x, y, "0", a, b);
        });
}
