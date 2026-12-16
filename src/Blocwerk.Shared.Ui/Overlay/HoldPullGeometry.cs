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
        return Between(sx, sy, sx + (ux * shaft), sy + (uy * shaft));
    }

    /// <summary>
    /// The two arrows of a squeeze axis (→•←): one on each side of the hold, outside it, pointing in at it along the axis.
    /// Null when the axis has no direction.
    /// </summary>
    /// <param name="x">The hold's normalized centre X.</param>
    /// <param name="y">The hold's normalized centre Y.</param>
    /// <param name="radius">The hold's normalized radius.</param>
    /// <param name="dx">The axis across the photo (either direction).</param>
    /// <param name="dy">The axis down the photo.</param>
    /// <returns>The two arrows, in viewBox units.</returns>
    public static (HoldPullArrowShape First, HoldPullArrowShape Second)? Squeeze(double x, double y, double radius, double dx, double dy)
    {
        var length = Math.Sqrt((dx * dx) + (dy * dy));
        if (!(length > 1e-6))
        {
            return null;
        }

        var (ux, uy) = (dx / length, dy / length);
        var (near, far) = (radius * 1.05, (radius * 1.05) + Math.Max(radius * 1.1, MinLength * 0.7));
        return (
            Between(x - (ux * far), y - (uy * far), x - (ux * near), y - (uy * near)),
            Between(x + (ux * far), y + (uy * far), x + (ux * near), y + (uy * near)));
    }

    /// <summary>
    /// The notch that shows a hold's direction without its arrow: a small wedge whose base sits on the outline and whose
    /// tip points along the pull vector, as SVG polygon points in viewBox units. Null when the vector has no direction.
    /// </summary>
    /// <param name="x">The hold's normalized centre X.</param>
    /// <param name="y">The hold's normalized centre Y.</param>
    /// <param name="reach">How far the outline is from the centre that way, normalized (<see cref="HoldOutlineReach"/>).</param>
    /// <param name="dx">The pull vector across the photo.</param>
    /// <param name="dy">The pull vector down the photo.</param>
    /// <param name="size">The wedge's height in viewBox units (the editor keeps it a constant size on screen).</param>
    /// <returns>The wedge: one base corner, the tip, the other base corner.</returns>
    public static string? Notch(double x, double y, double reach, double dx, double dy, double size)
    {
        var length = Math.Sqrt((dx * dx) + (dy * dy));
        if (!(length > 1e-6))
        {
            return null;
        }

        var (ux, uy) = (dx / length, dy / length);
        var (cx, cy, r) = (x * 100, y * 100, reach * 100);
        var (bx, by) = (cx + (ux * (r - (size * 0.25))), cy + (uy * (r - (size * 0.25))));
        var (tx, ty) = (cx + (ux * (r + size)), cy + (uy * (r + size)));
        var (px, py) = (-uy * size * 0.6, ux * size * 0.6);
        return $"{HoldShapeMarkup.F(bx + px)},{HoldShapeMarkup.F(by + py)} {HoldShapeMarkup.F(tx)},{HoldShapeMarkup.F(ty)} "
            + $"{HoldShapeMarkup.F(bx - px)},{HoldShapeMarkup.F(by - py)}";
    }

    /// <summary>An arrow from (sx, sy) to its tip at (ex, ey), in normalized units, as viewBox units.</summary>
    private static HoldPullArrowShape Between(double sx, double sy, double ex, double ey)
    {
        var shaft = Math.Sqrt(((ex - sx) * (ex - sx)) + ((ey - sy) * (ey - sy)));
        var (ux, uy) = ((ex - sx) / shaft, (ey - sy) / shaft);
        var head = shaft * 0.38;
        var (bx, by) = (ex - (ux * head), ey - (uy * head));
        var (px, py) = (-uy * head * 0.7, ux * head * 0.7);
        return new HoldPullArrowShape(
            sx * 100, sy * 100, ex * 100, ey * 100, (bx + px) * 100, (by + py) * 100, (bx - px) * 100, (by - py) * 100);
    }
}
