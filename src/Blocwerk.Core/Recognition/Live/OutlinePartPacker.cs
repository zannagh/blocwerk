// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Recognition.Live;

/// <summary>
/// Fills the parts of <see cref="OutlineParts"/> with groups of holds. The outliner judges "large" by the median of the holds it
/// is given, so a part closes only when it finds the same large holds in it as in the whole photo; until then it takes the
/// groups that move its median the right way for the fewest windows, not just the next ones.
/// </summary>
internal sealed class OutlinePartPacker(
    IReadOnlyList<OutlineBox> boxes, HashSet<int> boxed, Dictionary<int, List<int>> bases, IReadOnlyList<List<int>> windows)
{
    private readonly HashSet<int> owners = [.. windows.Select(w => w[0])];

    /// <summary>The groups in parts, near their order; every group is in exactly one.</summary>
    public List<List<int>> Pack(IEnumerable<List<int>> groups)
    {
        var left = groups.ToList();
        var parts = new List<List<int>>();
        var open = new List<int>();
        while (left.Count > 0)
        {
            var next = IsEnough(open) ? BestFor(open, left) : 0;
            open.AddRange(left[next]);
            left.RemoveAt(next);
            if (IsEnough(open) && IsComplete(open))
            {
                parts.Add(open);
                open = [];
            }
        }

        while (open.Count > 0)
        {
            if (parts.Count == 0 || IsComplete(open))
            {
                parts.Add(open);
                break;
            }

            open.AddRange(parts[^1]);
            parts.RemoveAt(parts.Count - 1);
        }

        return parts;
    }

    private bool IsEnough(List<int> part) => part.Count >= OutlineParts.Size || WindowsOf(part) >= OutlineParts.Windows;

    private int WindowsOf(List<int> group) => group.Count(owners.Contains);

    private bool IsComplete(List<int> part)
    {
        var (found, expected) = LargeHolds(part);
        return found.Count == expected.Count && expected.All(b => found.TryGetValue(b, out var on) && on.SequenceEqual(bases[b]));
    }

    private (Dictionary<int, List<int>> Found, List<int> Expected) LargeHolds(List<int> part)
    {
        var ids = part.Where(boxed.Contains).ToList();
        return (OutlineWindows.Bases(boxes, ids), ids.Where(bases.ContainsKey).ToList());
    }

    /// <summary>
    /// Which of the groups left does most for a part that is not complete, per window and up to what it lacks; the next one when
    /// none helps. A long group only when no other helps: it would hold back what is shown early.
    /// </summary>
    private int BestFor(List<int> part, List<List<int>> left)
    {
        var (found, expected) = LargeHolds(part);
        var missed = expected.Where(b => !found.ContainsKey(b)).Select(b => boxes[b].Area).ToList();
        var wrong = found.Keys.Where(b => !bases.ContainsKey(b)).Select(b => boxes[b].Area).ToList();
        if (missed.Count + wrong.Count == 0)
        {
            return 0;
        }

        // A large hold that is missed needs a median of at most this, one that is wrongly taken for one needs more.
        var limit = (missed.Count > 0 ? missed.Min() : wrong.Max()) / OutlineWindows.MinBaseFactor;
        int Net(List<int> group) => group.Where(boxed.Contains).Sum(i => boxes[i].Area <= limit == missed.Count > 0 ? 1 : -1);
        var lacking = 2 - Net(part);
        var helpful = left.Select((group, at) => (Group: group, At: at, Net: Net(group))).Where(g => g.Net > 0)
            .OrderBy(g => OutlineParts.IsLong(g.Group))
            .ThenByDescending(g => (double)Math.Min(g.Net, lacking) / WindowsOf(g.Group))
            .ToList();
        return helpful.Count > 0 ? helpful[0].At : 0;
    }
}
