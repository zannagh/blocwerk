// <copyright file="UnchangedLook.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using SkiaSharp;

namespace Blocwerk.Core.LookOver;

/// <summary>
/// Does a hold the update could not find still look the same? The old photo around the old hold is laid on the new
/// photo around the spot it was kept at, both at one scale: the lightness has to match closely, near the spot, and the
/// colour inside the hold's outline has to match once the light is taken out with the bare wall around it. The limits
/// were set on earlier updates of a real wall and then frozen; they let through some dark holds of another colour
/// (black for dark blue), which is why such holds are only grouped for one confirm and never kept without asking.
/// Pure: no database, no files.
/// </summary>
internal static class UnchangedLook
{
    /// <summary>The least correlation of the two pictures.</summary>
    public const double MinPicture = 0.85;

    /// <summary>The farthest the best match may lie from the spot, in hold radii.</summary>
    public const double MaxShift = 0.35;

    /// <summary>The largest colour difference, Lab units.</summary>
    public const double MaxColour = 10;

    private const int Side = 96;
    private const int Margin = 32;

    /// <summary>Compares the old hold with the new photo at its spot.</summary>
    /// <param name="before">The old photo.</param>
    /// <param name="old">The old hold's centre on it, px.</param>
    /// <param name="radiusPx">The old hold's radius on it, px.</param>
    /// <param name="now">The new photo.</param>
    /// <param name="spot">Where the hold was kept on it, px.</param>
    /// <param name="scale">New photo pixels per old photo pixel there.</param>
    /// <param name="outline">The old hold's outline around its centre, old photo px; null takes a circle.</param>
    /// <returns>The verdict.</returns>
    public static LookVerdict Compare(
        SKBitmap before, (double X, double Y) old, double radiusPx, SKBitmap now, (double X, double Y) spot, double scale, IReadOnlyList<(double X, double Y)>? outline)
    {
        var radius = Math.Max(radiusPx, 12);
        var k = Side / (2 * 1.7 * radius);
        var a = LookPatch.Cut(before, old.X, old.Y, 1 / k, Side);
        var big = LookPatch.Cut(now, spot.X, spot.Y, scale / k, Side + (2 * Margin));
        var disc = Mask(p => Math.Sqrt((p.X * p.X) + (p.Y * p.Y)) <= k * radius * 1.12);
        var (picture, left, top) = BestMatch(LookPatch.Blur(a.Lightness(), Side, 1.2), LookPatch.Blur(big.Lightness(), big.Size, 1.2), big.Size, disc);
        var shift = Math.Sqrt(Math.Pow(left - Margin, 2) + Math.Pow(top - Margin, 2)) / (k * radius);
        if (picture < MinPicture || shift > MaxShift)
        {
            return new LookVerdict(picture, shift, null);
        }

        var shape = outline is { Count: >= 3 }
            ? outline.Select(p => (p.X * k, p.Y * k)).ToList()
            : Enumerable.Range(0, 24).Select(i => (0.7 * radius * k * Math.Cos(i * Math.PI / 12), 0.7 * radius * k * Math.Sin(i * Math.PI / 12))).ToList();
        return new LookVerdict(picture, shift, Colour(a, big.Window(left, top, Side), shape));
    }

    /// <summary>The colour difference inside the outline, the light of the new picture matched to the old on the ring of wall around it.</summary>
    private static double? Colour(LookPatch before, LookPatch now, List<(double X, double Y)> shape)
    {
        var inner = Mask(p => Inside(p, shape, 0.75));
        var ring = Mask(p => Inside(p, shape, 1.75) && !Inside(p, shape, 1.2));
        if (inner.Length < 20 || ring.Length < 40)
        {
            return null;
        }

        var (a, b) = (Linear(before.Blurred(1)), Linear(now.Blurred(1)));
        var gain = Enumerable.Range(0, 3)
            .Select(c => Math.Clamp(Median(ring.Select(i => (double)a[c][i])) / Math.Max(Median(ring.Select(i => (double)b[c][i])), 1e-3), 0.4, 2.5))
            .ToArray();
        var la = inner.Select(i => LookColour.Lab(a[0][i], a[1][i], a[2][i])).ToList();
        var lb = inner.Select(i => LookColour.Lab(b[0][i] * gain[0], b[1][i] * gain[1], b[2][i] * gain[2])).ToList();
        var whole = Distance(
            (Median(la.Select(p => p.L)), Median(la.Select(p => p.A)), Median(la.Select(p => p.B))),
            (Median(lb.Select(p => p.L)), Median(lb.Select(p => p.A)), Median(lb.Select(p => p.B))));
        var pixel = Median(la.Zip(lb, Distance));
        return Math.Max(whole, pixel);
    }

    /// <summary>Where the old picture fits best in the larger new one: the masked normalised correlation at every offset.</summary>
    private static (double Score, int Left, int Top) BestMatch(float[] template, float[] image, int imageSide, int[] mask)
    {
        var mean = mask.Average(i => template[i]);
        var centred = mask.Select(i => template[i] - mean).ToArray();
        var spread = centred.Sum(t => t * t);
        var best = (Score: -1.0, Left: Margin, Top: Margin);
        for (var top = 0; top <= imageSide - Side; top++)
        {
            for (var left = 0; left <= imageSide - Side; left++)
            {
                var (sum, squares, product) = (0.0, 0.0, 0.0);
                for (var n = 0; n < mask.Length; n++)
                {
                    var i = mask[n];
                    var w = image[((top + (i / Side)) * imageSide) + left + (i % Side)];
                    (sum, squares, product) = (sum + w, squares + (w * w), product + (centred[n] * w));
                }

                var variance = squares - (sum * sum / mask.Length);
                var score = variance > 1e-9 && spread > 1e-9 ? product / Math.Sqrt(spread * variance) : -1;
                if (score > best.Score)
                {
                    best = (score, left, top);
                }
            }
        }

        return best;
    }

    /// <summary>The pixels of the patch whose offset from its centre passes <paramref name="test"/>.</summary>
    private static int[] Mask(Func<(double X, double Y), bool> test) =>
        Enumerable.Range(0, Side * Side).Where(i => test(((i % Side) - (Side / 2.0), (i / Side) - (Side / 2.0)))).ToArray();

    private static bool Inside((double X, double Y) p, List<(double X, double Y)> shape, double grow)
    {
        var inside = false;
        for (int i = 0, j = shape.Count - 1; i < shape.Count; j = i++)
        {
            var (a, b) = ((shape[i].X * grow, shape[i].Y * grow), (shape[j].X * grow, shape[j].Y * grow));
            if ((a.Item2 > p.Y) != (b.Item2 > p.Y) && p.X < ((b.Item1 - a.Item1) * (p.Y - a.Item2) / (b.Item2 - a.Item2)) + a.Item1)
            {
                inside = !inside;
            }
        }

        return inside;
    }

    private static float[][] Linear(LookPatch patch) =>
        [.. new[] { patch.R, patch.G, patch.B }.Select(plane => plane.Select(v => (float)LookColour.Linear(v)).ToArray())];

    private static double Distance((double L, double A, double B) p, (double L, double A, double B) q) =>
        Math.Sqrt(Math.Pow(p.L - q.L, 2) + Math.Pow(p.A - q.A, 2) + Math.Pow(p.B - q.B, 2));

    private static double Median(IEnumerable<double> values)
    {
        var sorted = values.Order().ToArray();
        return sorted.Length == 0 ? 0 : sorted.Length % 2 == 1 ? sorted[sorted.Length / 2] : (sorted[(sorted.Length / 2) - 1] + sorted[sorted.Length / 2]) / 2;
    }
}
