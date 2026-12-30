// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;

namespace Blocwerk.Core.Recognition.Live;

/// <summary>Where a seed lies on the photo, in pixels: its detector box, or the square around its radius.</summary>
internal readonly record struct OutlineBox(double Left, double Top, double Right, double Bottom)
{
    /// <summary>Gets the longer side.</summary>
    public double LongSide => Math.Max(Right - Left, Bottom - Top);

    /// <summary>Gets the area; zero for a box that is turned inside out, as the overlap of two apart ones is.</summary>
    public double Area => Math.Max(0, Right - Left) * Math.Max(0, Bottom - Top);

    /// <summary>Gets the centre.</summary>
    public (double X, double Y) Centre => ((Left + Right) / 2, (Top + Bottom) / 2);

    /// <summary>The box of <paramref name="seed"/> on a photo of this size.</summary>
    public static OutlineBox Of(HoldSeed seed, int width, int height)
    {
        double side = 2 * seed.Radius * Math.Max(width, height);
        double w = HasBox(seed) ? seed.BoxWidth!.Value * width : side, h = HasBox(seed) ? seed.BoxHeight!.Value * height : side;
        double x = seed.X * width, y = seed.Y * height;
        return new OutlineBox(x - (w / 2), y - (h / 2), x + (w / 2), y + (h / 2));
    }

    /// <summary>Whether the detector gave the seed a box; without one it is outlined by colour, on its own.</summary>
    public static bool HasBox(HoldSeed seed) => seed is { BoxWidth: > 0, BoxHeight: > 0 };

    /// <summary>Whether the point lies in the box.</summary>
    public bool Contains((double X, double Y) point) => point.X >= Left && point.X <= Right && point.Y >= Top && point.Y <= Bottom;

    /// <summary>What both boxes cover.</summary>
    public OutlineBox Shared(OutlineBox other) =>
        new(Math.Max(Left, other.Left), Math.Max(Top, other.Top), Math.Min(Right, other.Right), Math.Min(Bottom, other.Bottom));
}
