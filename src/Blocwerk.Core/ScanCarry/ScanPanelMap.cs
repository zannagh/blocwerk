// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Geometry;

namespace Blocwerk.Core.ScanCarry;

/// <summary>
/// How a scan panel's picture maps onto the wall, learned from its own detections: each carries its spot on the picture
/// and on a facet, and a render of a flat facet is a plain perspective. No camera has to be stored. Pure.
/// </summary>
internal sealed class ScanPanelMap
{
    private const int MinHolds = 6;
    private const double ImageScale = 1000;

    private readonly Dictionary<string, PlaneHomography> toWall = new();
    private readonly Dictionary<string, PlaneHomography> toImage = new();

    /// <summary>The map of one panel.</summary>
    /// <param name="points">Per detection: picture spot (fractions) and wall spot.</param>
    public ScanPanelMap(IEnumerable<(double X, double Y, string Facet, double A, double B)> points)
    {
        foreach (var facet in points.GroupBy(p => p.Facet).Where(g => g.Count() >= MinHolds))
        {
            var pairs = facet.ToList();
            var forward = PlaneHomography.Fit(pairs.Select(p => new PointCorrespondence(p.X * ImageScale, p.Y * ImageScale, p.A, p.B)).ToList());
            var back = PlaneHomography.Fit(pairs.Select(p => new PointCorrespondence(p.A, p.B, p.X * ImageScale, p.Y * ImageScale)).ToList());
            if (forward is not null && back is not null)
            {
                (toWall[facet.Key], toImage[facet.Key]) = (forward, back);
            }
        }
    }

    /// <summary>The picture spot (fractions) of a wall spot, or null when it is not on the picture.</summary>
    public (double X, double Y)? ToImage(string facet, double a, double b)
    {
        if (!toImage.TryGetValue(facet, out var map))
        {
            return null;
        }

        var (x, y) = map.Apply(a, b);
        (x, y) = (x / ImageScale, y / ImageScale);
        return x is >= 0 and <= 1 && y is >= 0 and <= 1 ? (x, y) : null;
    }

    /// <summary>The wall spot under a picture spot (fractions), or null for a facet the picture does not show.</summary>
    public (double A, double B)? ToWall(string facet, double x, double y) =>
        toWall.TryGetValue(facet, out var map) ? map.Apply(x * ImageScale, y * ImageScale) : null;

    /// <summary>Half the size in mm of a circle of <paramref name="radius"/> (fraction of the longer side) at a picture spot.</summary>
    public double? HalfMm(string? facet, double x, double y, double radius, int width, int height)
    {
        if (facet is null || !toWall.TryGetValue(facet, out var map))
        {
            return null;
        }

        var dx = radius * Math.Max(width, height) / width;
        var (a1, b1) = map.Apply((x - dx) * ImageScale, y * ImageScale);
        var (a2, b2) = map.Apply((x + dx) * ImageScale, y * ImageScale);
        var mm = Math.Sqrt(((a1 - a2) * (a1 - a2)) + ((b1 - b2) * (b1 - b2))) / 2;
        return double.IsFinite(mm) && mm > 0 ? mm : null;
    }
}
