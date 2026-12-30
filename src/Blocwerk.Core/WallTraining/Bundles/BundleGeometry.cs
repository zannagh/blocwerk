// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Detection.Outlines;
using Blocwerk.Core.Entities;

namespace Blocwerk.Core.WallTraining.Bundles;

/// <summary>From the app's photo fractions to pixels of the bundle image, rounded to a tenth of a pixel.</summary>
public sealed class BundleGeometry(int width, int height)
{
    public int Width => width;

    public int Height => height;

    /// <summary>The hold's outer ring in pixels: its traced outline, or its circle.</summary>
    public double[][] Outline(TrainingHold hold) =>
        [.. HoldShapePolygon.Of(TrainingHoldMapper.ToHold(hold, Guid.Empty)).Select(p => Point(p.X, p.Y))];

    public double[][][]? Holes(TrainingHold hold) =>
        hold.Holes is { Count: > 0 } holes
            ? [.. holes.Select(ring => ring.Select(p => Point(hold.X + p.Dx, hold.Y + p.Dy)).ToArray())]
            : null;

    public double[][] Ring(IEnumerable<TrainingPoint> points) => [.. points.Select(p => Point(p.X, p.Y))];

    /// <summary>An arrow as a direction of length 1 in pixels: its fractions point elsewhere on a photo that is not square.</summary>
    public double[]? Direction(ShapePoint? arrow)
    {
        if (!Hold.IsValidPull(arrow))
        {
            return null;
        }

        var (x, y) = (arrow!.Dx * width, arrow.Dy * height);
        var length = Math.Sqrt((x * x) + (y * y));
        return [Unit(x / length), Unit(y / length)];
    }

    /// <summary>Left, top, width, height of a ring.</summary>
    public static double[] Box(double[][] ring)
    {
        var (left, top) = (ring.Min(p => p[0]), ring.Min(p => p[1]));
        return [left, top, Round(ring.Max(p => p[0]) - left), Round(ring.Max(p => p[1]) - top)];
    }

    public double[] Point(double x, double y) => [Round(x * width), Round(y * height)];

    // Plus zero, so that a tiny negative is written 0 and not -0.
    private static double Unit(double value) => Math.Round(value, 4, MidpointRounding.AwayFromZero) + 0d;

    private static double Round(double value) => Math.Round(value, 1, MidpointRounding.AwayFromZero);
}
