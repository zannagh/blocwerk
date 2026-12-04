// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallUndo;

/// <summary>Which hold of the undone version belongs to which old hold.</summary>
/// <param name="OldHolds">The holds that come back.</param>
/// <param name="UndoneHolds">The holds of the undone version.</param>
/// <param name="Successors">Old hold to undone hold.</param>
/// <param name="Existing">Every hold of the wall that still exists.</param>
public sealed record UndoLineage(
    IReadOnlySet<Guid> OldHolds,
    IReadOnlySet<Guid> UndoneHolds,
    IReadOnlyDictionary<Guid, Guid> Successors,
    IReadOnlySet<Guid> Existing)
{
    private ILookup<Guid, Guid> Predecessors { get; } = Successors.ToLookup(s => s.Value, s => s.Key);

    /// <summary>The old holds that became <paramref name="hold"/>.</summary>
    public IReadOnlyList<Guid> Before(Guid hold) => Predecessors[hold].ToList();

    /// <summary>The one old hold of a hold made or used since; the hold itself when the update did not touch it; else null.</summary>
    public Guid? Back(Guid hold)
    {
        if (!UndoneHolds.Contains(hold))
        {
            return hold;
        }

        var old = Before(hold);
        return old.Count == 1 ? old[0] : null;
    }
}
