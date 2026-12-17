// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Documents;

namespace Blocwerk.Shared.Ui.Overlay;

/// <summary>
/// How far a hold's drawn outline is from its centre in one direction, in normalized units: where a mark that sits ON
/// the outline (the pull notch, the missing-colour dot) goes. The three shapes <see cref="HoldShape"/> draws: the traced
/// polygon, a foot's square, and the circle.
/// </summary>
public static class HoldOutlineReach
{
    /// <summary>The distance from the centre to the outline along the unit direction (<paramref name="ux"/>, <paramref name="uy"/>).</summary>
    /// <param name="shape">The traced outline as offsets from the centre, or null.</param>
    /// <param name="radius">The drawn radius (a foot's already shrunk), normalized.</param>
    /// <param name="foot">True for a foot without a traced outline, drawn as a square of half-side <paramref name="radius"/>.</param>
    /// <param name="ux">The direction across the photo, of length 1.</param>
    /// <param name="uy">The direction down the photo.</param>
    /// <returns>The distance; the radius when a degenerate outline has no edge that way.</returns>
    public static double Along(IReadOnlyList<DocumentPoint>? shape, double radius, bool foot, double ux, double uy)
    {
        if (shape is { Count: >= 3 })
        {
            return PolygonReach(shape, ux, uy) ?? radius;
        }

        if (foot)
        {
            var axis = Math.Max(Math.Abs(ux), Math.Abs(uy));
            return axis > 1e-9 ? radius / axis : radius;
        }

        return radius;
    }

    // The farthest crossing of the ray from the centre with the polygon's edges: the outer edge seen from the centre,
    // also for a concave outline the ray crosses more than once.
    private static double? PolygonReach(IReadOnlyList<DocumentPoint> shape, double ux, double uy)
    {
        double? best = null;
        for (int i = 0, j = shape.Count - 1; i < shape.Count; j = i++)
        {
            var (ax, ay, bx, by) = (shape[j].Dx, shape[j].Dy, shape[i].Dx, shape[i].Dy);
            var (ex, ey) = (bx - ax, by - ay);
            var denominator = (ux * ey) - (uy * ex);
            if (Math.Abs(denominator) < 1e-12)
            {
                continue;
            }

            // Centre + t·u = a + s·e: t along the ray, s along the edge.
            var t = ((ax * ey) - (ay * ex)) / denominator;
            var s = ((ax * uy) - (ay * ux)) / denominator;
            if (t > 0 && s >= -1e-9 && s <= 1 + 1e-9 && (best is null || t > best))
            {
                best = t;
            }
        }

        return best;
    }
}
