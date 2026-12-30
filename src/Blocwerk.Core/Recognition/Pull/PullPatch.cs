// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Recognition.Pull;

/// <summary>
/// What the pull direction model sees of one hold: a square of the photo around its outline, and the outline itself, as four
/// planes (red, green, blue, outline) of <see cref="Side"/> by <see cref="Side"/> bytes. It follows the model's reference
/// step by step, because the model answers differently to a square cut another way: bicubic (a = -1) without smoothing first,
/// cut off to whole numbers, black outside the photo.
/// </summary>
internal static class PullPatch
{
    /// <summary>The square's side in the model's pixels.</summary>
    public const int Side = 320;

    /// <summary>The bytes of one patch.</summary>
    public const int Length = 4 * Side * Side;

    /// <summary>The outline is looked up at this many points across and down in each pixel.</summary>
    private const int Points = 2;

    /// <summary>The square to cut, in photo pixels: its left, its top and its side.</summary>
    /// <param name="ring">The outer ring, in photo pixels.</param>
    public static (double Left, double Top, double Side) Square(IReadOnlyList<(double X, double Y)> ring)
    {
        double left = ring.Min(p => p.X), right = ring.Max(p => p.X), top = ring.Min(p => p.Y), bottom = ring.Max(p => p.Y);
        var side = 1.6 * Math.Max(2.2 * Math.Max(right - left, bottom - top), 90);
        return (((left + right) / 2) - (side / 2), ((top + bottom) / 2) - (side / 2), side);
    }

    /// <summary>Cuts the patch of one hold.</summary>
    /// <param name="photo">The photo.</param>
    /// <param name="ring">The outer ring, in photo pixels.</param>
    /// <param name="holes">The inner rings, in photo pixels.</param>
    /// <param name="patch">Where it goes, <see cref="Length"/> bytes.</param>
    public static void Cut(
        PullPhoto photo, IReadOnlyList<(double X, double Y)> ring, IReadOnlyList<IReadOnlyList<(double X, double Y)>> holes, Span<byte> patch)
    {
        var (left, top, side) = Square(ring);
        CutColors(photo, left, top, side, patch);

        var inside = Covered(ring, left, top, side);
        foreach (var hole in holes)
        {
            var open = Covered(hole, left, top, side);
            for (var i = 0; i < inside.Length; i++)
            {
                inside[i] &= !open[i];
            }
        }

        CutOutline(inside, patch[(3 * Side * Side)..]);
    }

    private static void CutColors(PullPhoto photo, double left, double top, double side, Span<byte> patch)
    {
        var columns = Samples(left, side);
        var rows = Samples(top, side);
        for (var v = 0; v < Side; v++)
        {
            for (var u = 0; u < Side; u++)
            {
                var within = rows[v].At >= 0 && rows[v].At < photo.Height && columns[u].At >= 0 && columns[u].At < photo.Width;
                for (var color = 0; color < 3; color++)
                {
                    patch[(((color * Side) + v) * Side) + u] = within ? Sample(photo, columns[u], rows[v], color) : (byte)0;
                }
            }
        }
    }

    private static byte Sample(PullPhoto photo, (double At, int First, double[] Weights) column, (double At, int First, double[] Weights) row, int color)
    {
        double sum = 0;
        for (var j = 0; j < 4; j++)
        {
            double across = 0;
            for (var i = 0; i < 4; i++)
            {
                across += photo.At(column.First + i, row.First + j, color) * column.Weights[i];
            }

            sum += across * row.Weights[j];
        }

        return (byte)Math.Clamp(sum, 0, 255);
    }

    /// <summary>For each of the patch's pixels along one side: where its centre lies, the first of the four photo pixels around it, and their weights.</summary>
    private static (double At, int First, double[] Weights)[] Samples(double start, double side)
    {
        var samples = new (double At, int First, double[] Weights)[Side];
        for (var i = 0; i < Side; i++)
        {
            var at = start + ((i + 0.5) * side / Side);
            var before = Math.Floor(at - 0.5);
            var d = at - 0.5 - before;
            double d2 = d * d, d3 = d2 * d;
            samples[i] = (at, (int)before - 1, [-d + (2 * d2) - d3, 1 - (2 * d2) + d3, d + d2 - d3, -d2 + d3]);
        }

        return samples;
    }

    /// <summary>Which points of the fine grid lie in the ring (even-odd).</summary>
    private static bool[] Covered(IReadOnlyList<(double X, double Y)> ring, double left, double top, double side)
    {
        const int across = Side * Points;
        var hit = new bool[across * across];
        for (var k = 0; k < ring.Count; k++)
        {
            var (x1, y1) = ring[k];
            var (x2, y2) = ring[(k + 1) % ring.Count];
            for (var row = 0; row < across; row++)
            {
                var y = top + ((row + 0.5) * side / across);
                if ((y1 > y) == (y2 > y))
                {
                    continue;
                }

                var cross = ((x2 - x1) * (y - y1) / (y2 - y1)) + x1;
                for (var column = 0; column < across && left + ((column + 0.5) * side / across) < cross; column++)
                {
                    hit[(row * across) + column] ^= true;
                }
            }
        }

        return hit;
    }

    private static void CutOutline(bool[] inside, Span<byte> plane)
    {
        const int across = Side * Points;
        for (var v = 0; v < Side; v++)
        {
            for (var u = 0; u < Side; u++)
            {
                var hits = 0;
                for (var p = 0; p < Points * Points; p++)
                {
                    hits += inside[(((v * Points) + (p / Points)) * across) + (u * Points) + (p % Points)] ? 1 : 0;
                }

                plane[(v * Side) + u] = (byte)Math.Floor((hits * 255.0 / (Points * Points)) + 0.5);
            }
        }
    }
}
