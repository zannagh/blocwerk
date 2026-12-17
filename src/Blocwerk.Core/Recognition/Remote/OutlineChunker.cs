// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;

namespace Blocwerk.Core.Recognition.Remote;

/// <summary>
/// Cuts the seeds of one photo into contiguous strips for several recognition processes to outline at once. Seeds whose
/// boxes overlap or touch stay in one chunk, so the joint pass still sees them together: boxes are grown by
/// <see cref="Growth"/>, those of big holds (bases, at least <see cref="BigFactor"/> times the median box area) by
/// <see cref="BigGrowth"/>, as a base's crop reaches that far. Pure and deterministic: the same seeds give the same chunks.
/// The outlines of a split batch are close to, not identical with, those of the same seeds outlined in one call: the joint
/// pass of a chunk sees only its own seeds.
/// </summary>
internal static class OutlineChunker
{
    private const double Growth = 1.12;
    private const double BigGrowth = 2.0;
    private const double BigFactor = 4.0;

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

        var boxes = Boxes(seeds, width, height);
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

    private static (double X, double Y, double HalfWidth, double HalfHeight)[] Boxes(IReadOnlyList<HoldSeed> seeds, int width, int height)
    {
        var raw = seeds.Select(seed => seed is { BoxWidth: { } w, BoxHeight: { } h }
            ? (seed.X, seed.Y, HalfWidth: w / 2, HalfHeight: h / 2)
            : (seed.X, seed.Y, HalfWidth: seed.Radius * Math.Max(width, height) / width, HalfHeight: seed.Radius * Math.Max(width, height) / height)).ToArray();
        var areas = raw.Select(b => b.HalfWidth * b.HalfHeight).Order().ToArray();
        var median = areas[areas.Length / 2];
        return raw.Select(b =>
        {
            var growth = b.HalfWidth * b.HalfHeight >= BigFactor * median ? BigGrowth : Growth;
            return (b.X, b.Y, b.HalfWidth * growth, b.HalfHeight * growth);
        }).ToArray();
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
