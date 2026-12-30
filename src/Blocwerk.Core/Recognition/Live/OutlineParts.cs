// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;

namespace Blocwerk.Core.Recognition.Live;

/// <summary>
/// Cuts the outlines of one photo into small parts for somebody who watches, large and central holds first. The outlines and
/// the work stay those of one uncut run: a window is never split (each would be embedded again, most of the time there is),
/// and a large hold stays with the holds screwed onto it. Pure: the same seeds give the same parts.
/// </summary>
internal static class OutlineParts
{
    /// <summary>The holds that are enough for a part. Smaller parts cost more than about 5 % of the time in extra jobs.</summary>
    public const int Size = 25;

    /// <summary>The windows that are enough for a part, however few holds they show: they take most of its time, about a second each.</summary>
    public const int Windows = 8;

    /// <summary>A group of more than this many parts' holds waits until this many parts are out, so that something shows early.</summary>
    private const int EarlyParts = 3;

    private const int LumpParts = 2;

    /// <summary>The seed indices per part, each ascending; every index is in exactly one.</summary>
    public static IReadOnlyList<int[]> Plan(IReadOnlyList<HoldSeed> seeds, int width, int height)
    {
        var all = Enumerable.Range(0, seeds.Count).ToArray();
        if (seeds.Count <= Size || width <= 0 || height <= 0)
        {
            return [all];
        }

        var boxes = seeds.Select(s => OutlineBox.Of(s, width, height)).ToList();
        var boxed = all.Where(i => OutlineBox.HasBox(seeds[i])).ToHashSet();
        var bases = OutlineWindows.Bases(boxes, boxed);
        var windows = OutlineWindows.Plan(boxes, boxed, width, height);
        var groups = Ordered(Groups(boxes, boxed, bases, windows), boxes, width, height);
        return [.. new OutlinePartPacker(boxes, boxed, bases, windows).Pack(groups).Select(p => p.Order().ToArray())];
    }

    /// <summary>Whether a group is some parts long by itself.</summary>
    internal static bool IsLong(List<int> group) => group.Count > LumpParts * Size;

    /// <summary>What must stay together: the holds of a window, and a large hold with those on it and those whose centre it covers.</summary>
    private static List<List<int>> Groups(
        List<OutlineBox> boxes, HashSet<int> boxed, Dictionary<int, List<int>> bases, List<List<int>> windows)
    {
        var parent = Enumerable.Range(0, boxes.Count).ToArray();
        int Root(int i)
        {
            while (parent[i] != i)
            {
                parent[i] = parent[parent[i]];
                i = parent[i];
            }

            return i;
        }

        foreach (var window in windows)
        {
            foreach (var member in window)
            {
                parent[Root(member)] = Root(window[0]);
            }
        }

        foreach (var (large, on) in bases)
        {
            foreach (var other in on.Concat(boxed.Where(i => boxes[large].Contains(boxes[i].Centre))))
            {
                parent[Root(other)] = Root(large);
            }
        }

        return [.. Enumerable.Range(0, boxes.Count).GroupBy(Root).Select(g => g.ToList())];
    }

    /// <summary>Large and central groups first; the few that are many parts long only after the first parts.</summary>
    private static List<List<int>> Ordered(List<List<int>> groups, List<OutlineBox> boxes, int width, int height)
    {
        double Side(List<int> g) => g.Max(i => Math.Sqrt(boxes[i].Area));
        double FromMiddle(List<int> g) => Math.Sqrt(
            Math.Pow((g.Average(i => boxes[i].Centre.X) / width) - 0.5, 2) + Math.Pow((g.Average(i => boxes[i].Centre.Y) / height) - 0.5, 2));

        var largest = Math.Max(1e-9, groups.Max(Side));
        var sorted = groups.OrderBy(g => FromMiddle(g) - (Side(g) / largest)).ThenBy(g => g[0]).ToList();
        var lumps = sorted.Where(IsLong).ToList();
        var small = sorted.Where(g => !IsLong(g)).ToList();
        var early = 0;
        for (var holds = 0; early < small.Count && holds < EarlyParts * Size; early++)
        {
            holds += small[early].Count;
        }

        return [.. small.Take(early), .. lumps, .. small.Skip(early)];
    }
}
