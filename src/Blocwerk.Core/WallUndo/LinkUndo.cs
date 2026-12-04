// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallUndo;

/// <summary>What an undo does to the hold links.</summary>
/// <param name="Remove">The links (by ends) that point at the undone version.</param>
/// <param name="Add">The links that come back, named by OLD hold ids.</param>
/// <param name="Lost">Links made since that have no counterpart.</param>
public sealed record LinkUndo(IReadOnlySet<(Guid, Guid)> Remove, IReadOnlyList<LinkState> Add, int Lost)
{
    /// <summary>The same three-way rule as for boulders.</summary>
    public static LinkUndo Resolve(WallState before, WallState after, WallState now, UndoLineage lineage)
    {
        bool Undone(LinkState l) => lineage.UndoneHolds.Contains(l.A) || lineage.UndoneHolds.Contains(l.B);
        var afterKeys = after.Links.Select(l => l.Key()).ToHashSet();
        var nowKeys = now.Links.Select(l => l.Key()).ToHashSet();
        var add = new Dictionary<(Guid, Guid), LinkState>();
        foreach (var link in before.Links.Where(l => Returns(l, afterKeys, nowKeys, lineage)))
        {
            add[link.Key()] = link;
        }

        var lost = 0;
        foreach (var link in now.Links.Where(l => Undone(l) && !afterKeys.Contains(l.Key())))
        {
            if (lineage.Back(link.A) is { } a && lineage.Back(link.B) is { } b && a != b)
            {
                add.TryAdd(LinkState.KeyOf(a, b), link with { A = a, B = b });
            }
            else
            {
                lost++;
            }
        }

        return new LinkUndo(now.Links.Where(Undone).Select(l => l.Key()).ToHashSet(), [.. add.Values], lost);
    }

    private static bool Returns(LinkState link, HashSet<(Guid, Guid)> after, HashSet<(Guid, Guid)> now, UndoLineage lineage)
    {
        if (!lineage.OldHolds.Contains(link.A) && !lineage.OldHolds.Contains(link.B))
        {
            return false;
        }

        if (!lineage.Existing.Contains(link.A) || !lineage.Existing.Contains(link.B))
        {
            return false;
        }

        var (a, b) = (lineage.Successors.GetValueOrDefault(link.A, link.A), lineage.Successors.GetValueOrDefault(link.B, link.B));
        var image = LinkState.KeyOf(a, b);
        var takenOff = after.Contains(image) && !now.Contains(image) && lineage.Existing.Contains(a) && lineage.Existing.Contains(b);
        return !takenOff;
    }
}
