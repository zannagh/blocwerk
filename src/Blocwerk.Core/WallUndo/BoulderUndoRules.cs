// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallUndo;

/// <summary>
/// One boulder: before the update, right after it, and now. What nobody changed since goes back; what a person changed
/// since is kept. A boulder that uses a hold without a clear old hold stays with the undone version.
/// </summary>
public static class BoulderUndoRules
{
    public static BoulderUndo Resolve(
        BoulderState? before, BoulderState? after, BoulderState now, UndoLineage lineage, int fromGeneration, int undoneGeneration)
    {
        if (before is null || after is null)
        {
            return ResolveNew(now, lineage, fromGeneration, undoneGeneration);
        }

        var edited = !now.SameMarks(after);
        var marks = edited ? Merge(before, after, now, lineage) : before.Marks;
        if (marks is null)
        {
            return Keep(now, undoneGeneration);
        }

        var lostHold = after.Marks.Any(m => !lineage.Existing.Contains(m.Hold));
        var historic = now.Historic == after.Historic || lostHold ? before.Historic : now.Historic;

        // The holds go back with the boulder, so it has lost one only if it had before the update, or since then for good.
        var lost = historic && (now.Lost == after.Lost || lostHold ? before.Lost : now.Lost);
        var archived = now.Archived == after.Archived ? before.Archived : now.Archived;
        var review = edited || (now.Review == after.Review ? before.Review : now.Review);
        return new BoulderUndo(
            new BoulderState(
                now.Id, historic, archived, review && !historic && !archived, before.Generation, marks, now.Parent == after.Parent ? before.Parent : now.Parent, lost),
            Kept: false,
            edited);
    }

    /// <summary>A boulder the update did not change: set since, or brought back from the archive since.</summary>
    private static BoulderUndo ResolveNew(BoulderState now, UndoLineage lineage, int fromGeneration, int undoneGeneration)
    {
        var usesUndone = now.Marks.Any(m => lineage.UndoneHolds.Contains(m.Hold));
        var none = new BoulderState(now.Id, now.Historic, now.Archived, now.Review, now.Generation, []);
        var marks = Merge(none, none, now, lineage);
        return marks is null
            ? Keep(now, undoneGeneration)
            : new BoulderUndo(now with { Marks = marks, Review = now.Review || usesUndone, Generation = fromGeneration }, Kept: false, usesUndone);
    }

    private static BoulderUndo Keep(BoulderState now, int undoneGeneration) =>
        new(now with { Historic = true, Review = false, Generation = undoneGeneration }, Kept: true, Edited: false);

    /// <summary>The old holds plus what was changed since, or null when an added hold has no clear old hold.</summary>
    private static List<MarkState>? Merge(BoulderState before, BoulderState after, BoulderState now, UndoLineage lineage)
    {
        var afterMarks = after.Marks.ToDictionary(m => m.Hold);
        var nowMarks = now.Marks.ToDictionary(m => m.Hold);
        var kept = before.Marks.Select(b => Still(b, afterMarks, nowMarks, lineage)).OfType<MarkState>().ToDictionary(m => m.Hold);
        foreach (var added in now.Marks.Where(m => !afterMarks.ContainsKey(m.Hold)))
        {
            if (lineage.UndoneHolds.Contains(added.Hold) && lineage.Before(added.Hold).Any(kept.ContainsKey))
            {
                continue;
            }

            if (lineage.Back(added.Hold) is not { } old)
            {
                return null;
            }

            kept[old] = added with { Hold = old };
        }

        return [.. kept.Values];
    }

    /// <summary>The old mark, with a mark changed since; null when a person took the hold off since.</summary>
    private static MarkState? Still(
        MarkState mark, Dictionary<Guid, MarkState> after, Dictionary<Guid, MarkState> now, UndoLineage lineage)
    {
        Guid? image = after.ContainsKey(mark.Hold) ? mark.Hold
            : lineage.Successors.TryGetValue(mark.Hold, out var successor) ? successor : null;
        if (image is not { } id || !after.TryGetValue(id, out var was))
        {
            return mark;
        }

        if (now.TryGetValue(id, out var current))
        {
            return current == was ? mark : current with { Hold = mark.Hold };
        }

        return lineage.Existing.Contains(id) ? null : mark;
    }
}
