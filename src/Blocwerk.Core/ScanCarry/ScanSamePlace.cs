// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.LookOver;
using Blocwerk.Core.Services;

namespace Blocwerk.Core.ScanCarry;

/// <summary>
/// Whether a detection clearly is the old hold: it lies where the photos say the old hold is, its outline covers the
/// same ground, and its colour fits. Says nothing when one of them cannot be told. Pure.
/// </summary>
internal static class ScanSamePlace
{
    private const double MaxDistance = 0.3;
    private const double MinOverlap = 0.5;
    private const double MaxColour = 25;

    /// <summary>The pair is clearly one hold.</summary>
    /// <param name="old">The old hold.</param>
    /// <param name="expected">Where the matcher expects it on the new photo; null when it could not tell.</param>
    /// <param name="outline">Its outline as expected there, absolute; null keeps the old outline.</param>
    /// <param name="now">The detection.</param>
    /// <param name="size">The new photo's pixels.</param>
    /// <param name="colour">How far the colours are apart; null when not measured.</param>
    /// <returns>True when nothing is doubtful.</returns>
    public static bool IsClear(
        Hold old, HoldPositionNorm? expected, IReadOnlyList<HoldPositionNorm>? outline, Hold now, (int Width, int Height)? size, double? colour)
    {
        if (expected is not { } at || size is not { Width: > 0, Height: > 0 } photo || colour is not <= MaxColour)
        {
            return false;
        }

        var (dx, dy) = ((at.X - now.X) * photo.Width, (at.Y - now.Y) * photo.Height);
        var reach = MaxDistance * Math.Min(old.Radius, now.Radius) * Math.Max(photo.Width, photo.Height);
        var shape = outline is { Count: >= 3 }
            ? outline.Select(p => new ShapePoint { Dx = p.X - at.X, Dy = p.Y - at.Y }).ToList()
            : old.ShapePoints;
        return Math.Sqrt((dx * dx) + (dy * dy)) <= reach
            && SameSpotFinder.FootprintMatch(
                new HoldArea(at.X, at.Y, old.Radius, shape, size),
                new HoldArea(now.X, now.Y, now.Radius, now.ShapePoints, size)) >= MinOverlap;
    }
}
