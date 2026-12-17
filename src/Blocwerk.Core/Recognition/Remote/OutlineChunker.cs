// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;

namespace Blocwerk.Core.Recognition.Remote;

/// <summary>
/// Cuts the seeds of one photo into contiguous strips for several recognition processes to outline at once. Seeds whose
/// boxes (grown by <see cref="Growth"/>) overlap or touch, a base and the holds on it among them, stay in one chunk, so the
/// joint pass still sees them together. Pure and deterministic: the same seeds give the same chunks.
/// </summary>
internal static class OutlineChunker
{
    private const double Growth = 1.12;

    /// <summary>
    /// The seed indices of up to <paramref name="chunks"/> chunks, each ascending; the chunks cover every index once. Fewer chunks
    /// come back when overlapping seeds cannot be split up.
    /// </summary>
    public static IReadOnlyList<int[]> Split(IReadOnlyList<HoldSeed> seeds, int width, int height, int chunks)
    {
        var n = seeds.Count;
        if (chunks <= 1 || n < 2)
        {
            return [Enumerable.Range(0, n).ToArray()];
        }

        var boxes = seeds.Select(s => Box(s, width, height)).ToArray();
        var clusters = Cluster(boxes);
        var alongX = width >= height;
        var ordered = clusters
            .OrderBy(c => c.Average(i => alongX ? boxes[i].X : boxes[i].Y))
            .ThenBy(c => c[0])
            .ToList();

        var strips = new List<int>[chunks];
        var before = 0;
        foreach (var cluster in ordered)
        {
            var strip = Math.Min(chunks - 1, (int)((before + (cluster.Length / 2.0)) * chunks / n));
            (strips[strip] ??= []).AddRange(cluster);
            before += cluster.Length;
        }

        return strips.Where(s => s is { Count: > 0 }).Select(s => s.Order().ToArray()).ToList();
    }

    private static (double X, double Y, double HalfWidth, double HalfHeight) Box(HoldSeed seed, int width, int height)
    {
        var (halfWidth, halfHeight) = seed is { BoxWidth: { } w, BoxHeight: { } h }
            ? (w / 2, h / 2)
            : (seed.Radius * Math.Max(width, height) / width, seed.Radius * Math.Max(width, height) / height);
        return (seed.X, seed.Y, halfWidth * Growth, halfHeight * Growth);
    }

    /// <summary>Groups of seed indices (ascending) whose grown boxes overlap or touch, directly or through others.</summary>
    private static List<int[]> Cluster((double X, double Y, double HalfWidth, double HalfHeight)[] boxes)
    {
        var parent = Enumerable.Range(0, boxes.Length).ToArray();
        int Root(int i)
        {
            while (parent[i] != i)
            {
                parent[i] = parent[parent[i]];
                i = parent[i];
            }

            return i;
        }

        for (var i = 0; i < boxes.Length; i++)
        {
            for (var j = i + 1; j < boxes.Length; j++)
            {
                if (Math.Abs(boxes[i].X - boxes[j].X) <= boxes[i].HalfWidth + boxes[j].HalfWidth
                    && Math.Abs(boxes[i].Y - boxes[j].Y) <= boxes[i].HalfHeight + boxes[j].HalfHeight)
                {
                    parent[Root(i)] = Root(j);
                }
            }
        }

        return Enumerable.Range(0, boxes.Length).GroupBy(Root).Select(g => g.ToArray()).ToList();
    }
}
