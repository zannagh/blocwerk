// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Numerics;

namespace Blocwerk.Core.Services.HoldProducts.Grips;

/// <summary>
/// Painted points not yet found, by the cell of a grid they lie in, so that a triangle only meets the points near it.
/// </summary>
internal sealed class PaintCells
{
    private const float Size = 0.008f;

    // The least cosine between a point's normal and a triangle's: a mirrored surface faces another way.
    private const float Alike = 0.5f;

    private readonly Dictionary<(int X, int Y, int Z), List<PaintPoint>> cells = [];

    // The cells that hold a point, from and to: no walk goes outside, whatever the triangle.
    private readonly (int X, int Y, int Z) first;
    private readonly (int X, int Y, int Z) last;

    public PaintCells(IReadOnlyList<PaintPoint> points)
    {
        foreach (var point in points)
        {
            var key = Cell(point.Place);
            if (!cells.TryGetValue(key, out var cell))
            {
                cells[key] = cell = [];
            }

            cell.Add(point);
        }

        Left = points.Count;
        if (cells.Count > 0)
        {
            first = (cells.Keys.Min(k => k.X), cells.Keys.Min(k => k.Y), cells.Keys.Min(k => k.Z));
            last = (cells.Keys.Max(k => k.X), cells.Keys.Max(k => k.Y), cells.Keys.Max(k => k.Z));
        }
    }

    public int Left { get; private set; }

    /// <summary>How many points and cells were looked at.</summary>
    public long Work { get; private set; }

    /// <summary>
    /// Takes out the points within <paramref name="reach"/> of the triangle that face as it does. Stops once more than
    /// <paramref name="mostWork"/> was looked at.
    /// </summary>
    public void Take(Vector3 a, Vector3 b, Vector3 c, float reach, long mostWork, CancellationToken ct)
    {
        var face = Vector3.Cross(b - a, c - a);
        var normal = face / face.Length();
        var low = Cell(Vector3.Min(a, Vector3.Min(b, c)) - new Vector3(reach));
        var high = Cell(Vector3.Max(a, Vector3.Max(b, c)) + new Vector3(reach));
        var from = (X: Math.Max(low.X, first.X), Y: Math.Max(low.Y, first.Y), Z: Math.Max(low.Z, first.Z));
        var to = (X: Math.Min(high.X, last.X), Y: Math.Min(high.Y, last.Y), Z: Math.Min(high.Z, last.Z));

        // A triangle without area faces nowhere.
        if (!(face.Length() > 0) || from.X > to.X || from.Y > to.Y || from.Z > to.Z)
        {
            return;
        }

        foreach (var cell in Within(from, to))
        {
            ct.ThrowIfCancellationRequested();
            if (Work > mostWork)
            {
                return;
            }

            Take(cell, a, b, c, normal, reach);
        }
    }

    private static (int X, int Y, int Z) Cell(Vector3 point) =>
        ((int)MathF.Floor(point.X / Size), (int)MathF.Floor(point.Y / Size), (int)MathF.Floor(point.Z / Size));

    // The cells with points in the range; each step counts. A range larger than what is there walks what is there.
    private IEnumerable<List<PaintPoint>> Within((int X, int Y, int Z) from, (int X, int Y, int Z) to)
    {
        if ((to.X - from.X + 1d) * (to.Y - from.Y + 1d) * (to.Z - from.Z + 1d) > cells.Count)
        {
            foreach (var (key, cell) in cells)
            {
                Work++;
                if (key.X >= from.X && key.Y >= from.Y && key.Z >= from.Z && key.X <= to.X && key.Y <= to.Y && key.Z <= to.Z)
                {
                    yield return cell;
                }
            }

            yield break;
        }

        for (var x = from.X; x <= to.X; x++)
        {
            for (var y = from.Y; y <= to.Y; y++)
            {
                for (var z = from.Z; z <= to.Z; z++)
                {
                    Work++;
                    if (cells.TryGetValue((x, y, z), out var cell))
                    {
                        yield return cell;
                    }
                }
            }
        }
    }

    private void Take(List<PaintPoint> cell, Vector3 a, Vector3 b, Vector3 c, Vector3 normal, float reach)
    {
        for (var n = cell.Count - 1; n >= 0; n--)
        {
            Work++;
            if (Vector3.Dot(cell[n].Normal, normal) >= Alike
                && SurfaceDistance.Squared(cell[n].Place, a, b, c) <= reach * reach)
            {
                // Its place goes to the last one, which was looked at already.
                cell[n] = cell[^1];
                cell.RemoveAt(cell.Count - 1);
                Left--;
            }
        }
    }
}
