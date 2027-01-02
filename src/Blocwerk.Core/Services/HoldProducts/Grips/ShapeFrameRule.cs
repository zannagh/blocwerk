// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Numerics;

namespace Blocwerk.Core.Services.HoldProducts.Grips;

/// <summary>
/// Whether a new shape stands where the old one did, so its frame and paint still hold: 90 % of the painted points lie
/// within 4 mm of its surface, facing alike. Without a point to go by it does not, nor does a shape larger than a hold.
/// </summary>
internal static class ShapeFrameRule
{
    private const float Reach = 0.004f;

    private const double Kept = 0.9;

    private const float Largest = 5f;

    // A mesh made to be slow (huge triangles over each other) gives up: the new shape then starts without paint.
    private const long MostWork = 100_000_000;

    public static bool Keeps(
        IReadOnlyList<PaintPoint> paint, IReadOnlyList<Vector3> positions, IReadOnlyList<int> indices, CancellationToken ct = default)
    {
        if (paint.Count == 0 || !HoldSized(positions))
        {
            return false;
        }

        var allowed = paint.Count - (int)Math.Ceiling(paint.Count * Kept);
        var cells = new PaintCells(paint);
        for (var i = 0; i + 2 < indices.Count && cells.Left > allowed; i += 3)
        {
            ct.ThrowIfCancellationRequested();
            if (cells.Work > MostWork)
            {
                return false;
            }

            cells.Take(positions[indices[i]], positions[indices[i + 1]], positions[indices[i + 2]], Reach, MostWork, ct);
        }

        return cells.Left <= allowed;
    }

    private static bool HoldSized(IReadOnlyList<Vector3> positions)
    {
        if (positions.Count == 0 || positions.Any(p => !float.IsFinite(p.X) || !float.IsFinite(p.Y) || !float.IsFinite(p.Z)))
        {
            return false;
        }

        var box = positions.Aggregate(Vector3.Max) - positions.Aggregate(Vector3.Min);
        return box.X <= Largest && box.Y <= Largest && box.Z <= Largest;
    }
}
