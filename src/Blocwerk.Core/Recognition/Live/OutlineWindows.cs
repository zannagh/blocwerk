// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Recognition.Live;

/// <summary>
/// What the outliner does together, foretold from the boxes alone: the windows it embeds (the costly half of its work, shared by
/// the holds in a window) and the large holds it completes with the holds screwed onto them. A copy of <c>SegmentWindows</c> and
/// <c>BaseChildren</c> in zannagh/blocwerk-recognition; should they part ways, a split only costs more time.
/// </summary>
internal static class OutlineWindows
{
    /// <summary>A large hold's box is at least this many times the median box.</summary>
    public const double MinBaseFactor = 4;

    private const double Span = 6;
    private const int MinSide = 256;
    private const double MinRelativeSize = 0.4;
    private const double MaxRelativeSize = 1.6;
    private const double Margin = 0.5;
    private const double MaxAreaShare = 1.0 / 3;
    private const double MinInside = 0.3;
    private const int MinHoldsOnBase = 2;

    /// <summary>
    /// The windows over the boxes named by <paramref name="ids"/>, as their members; every id is in exactly one. Planned over only
    /// some of these windows' members, those windows come out the same: a hold joins the first window it fits.
    /// </summary>
    public static List<List<int>> Plan(IReadOnlyList<OutlineBox> boxes, IEnumerable<int> ids, int width, int height)
    {
        var left = ids.OrderByDescending(i => boxes[i].LongSide).ThenBy(i => i).ToList();
        var windows = new List<List<int>>();
        while (left.Count > 0)
        {
            var owner = boxes[left[0]];
            var window = Around(owner, width, height);
            var members = left.Where((id, n) => n == 0 || Fits(boxes[id], owner.LongSide, window)).ToList();
            var taken = members.ToHashSet();
            left.RemoveAll(taken.Contains);
            windows.Add(members);
        }

        return windows;
    }

    /// <summary>The large holds among <paramref name="ids"/> that carry others, each with the holds on it. Large is meant against the median of these ids.</summary>
    public static Dictionary<int, List<int>> Bases(IReadOnlyList<OutlineBox> boxes, IReadOnlyCollection<int> ids)
    {
        var found = new Dictionary<int, List<int>>();
        if (ids.Count == 0)
        {
            return found;
        }

        var median = ids.Select(i => boxes[i].Area).Order().ElementAt(ids.Count / 2);
        foreach (var id in ids.Where(i => boxes[i].Area >= MinBaseFactor * median))
        {
            var on = ids.Where(k => k != id && LiesOn(boxes[k], boxes[id])).Order().ToList();
            if (on.Count >= MinHoldsOnBase)
            {
                found[id] = on;
            }
        }

        return found;
    }

    private static bool LiesOn(OutlineBox hold, OutlineBox large) =>
        hold.Area > 0 && hold.Area <= MaxAreaShare * large.Area && hold.Shared(large).Area >= MinInside * hold.Area;

    private static OutlineBox Around(OutlineBox box, int width, int height)
    {
        var side = Math.Ceiling(Math.Max(MinSide, Span * box.LongSide));
        double w = Math.Min(width, side), h = Math.Min(height, side);
        var x = Math.Clamp(Math.Round(box.Centre.X - (w / 2)), 0, width - w);
        var y = Math.Clamp(Math.Round(box.Centre.Y - (h / 2)), 0, height - h);
        return new OutlineBox(x, y, x + w, y + h);
    }

    private static bool Fits(OutlineBox box, double ownerSide, OutlineBox window)
    {
        var side = box.LongSide;
        var room = Margin * side;
        return side >= MinRelativeSize * ownerSide && side <= MaxRelativeSize * ownerSide
            && box.Left - room >= window.Left && box.Top - room >= window.Top
            && box.Right + room <= window.Right && box.Bottom + room <= window.Bottom;
    }
}
