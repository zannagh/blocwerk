// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Shared.Ui.Overlay;

/// <summary>
/// Where a hold's pull arrow is drawn, in the overlays' 0..100 viewBox: from just outside the hold, along the stored
/// pull vector, with a two-stroke head. Every point lies on the vector's own line in the photo's normalized space, so
/// the arrow points where it was dragged on a photo of any aspect.
/// </summary>
public static class HoldPullGeometry
{
    private const double MinLength = 0.03;

    /// <summary>The arrow's shaft and head, or null when the vector has no direction.</summary>
    /// <param name="x">The hold's normalized centre X.</param>
    /// <param name="y">The hold's normalized centre Y.</param>
    /// <param name="radius">The hold's normalized radius.</param>
    /// <param name="dx">The pull vector across the photo.</param>
    /// <param name="dy">The pull vector down the photo.</param>
    /// <returns>The arrow, in viewBox units.</returns>
    public static HoldPullArrowShape? Arrow(double x, double y, double radius, double dx, double dy)
    {
        var length = Math.Sqrt((dx * dx) + (dy * dy));
        if (!(length > 1e-6))
        {
            return null;
        }

        var (ux, uy) = (dx / length, dy / length);
        var shaft = Math.Max(radius * 1.6, MinLength);
        var (sx, sy) = (x + (ux * radius * 1.05), y + (uy * radius * 1.05));
        var (ex, ey) = (sx + (ux * shaft), sy + (uy * shaft));
        var head = shaft * 0.38;
        var (bx, by) = (ex - (ux * head), ey - (uy * head));
        var (px, py) = (-uy * head * 0.7, ux * head * 0.7);
        return new HoldPullArrowShape(
            sx * 100, sy * 100, ex * 100, ey * 100, (bx + px) * 100, (by + py) * 100, (bx - px) * 100, (by - py) * 100);
    }
}
