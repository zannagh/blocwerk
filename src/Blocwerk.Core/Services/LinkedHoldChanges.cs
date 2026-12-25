// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services;

/// <summary>
/// Which holds of a link group are the same physical hold still. A wall update carries a link on also when it calls the
/// hold changed; a linked panel the update left out then shows the hold that was there before, with its pull, squeeze and
/// product. The lineage keeps that step (<see cref="HoldGenerationLinkKind.Changed"/>), so the group is split there: photos
/// from before a change share nothing with those from after it.
/// </summary>
internal sealed class LinkedHoldChanges
{
    private readonly ILookup<Guid, (Guid? OldId, bool Changed, int Generation)> steps;

    private LinkedHoldChanges(ILookup<Guid, (Guid? OldId, bool Changed, int Generation)> steps)
    {
        this.steps = steps;
    }

    /// <summary>Reads the lineage <see cref="Split"/> needs for these holds; nothing when all are of one generation.</summary>
    public static async Task<LinkedHoldChanges> LoadAsync(
        BlocwerkDbContext db, Guid wallId, IReadOnlyCollection<Hold> holds, CancellationToken ct = default)
    {
        List<(Guid NewId, Guid? OldId, bool Changed, int Generation)> steps = [];
        if (holds.Select(h => h.Generation).Distinct().Count() > 1)
        {
            var oldest = holds.Min(h => h.Generation);
            var links = await db.HoldGenerationLinks.AsNoTracking()
                .Where(l => l.WallId == wallId && l.NewHoldId != null && l.ToGeneration > oldest)
                .Select(l => new { NewId = l.NewHoldId!.Value, l.OldHoldId, l.Kind, l.ToGeneration })
                .ToListAsync(ct);
            steps = [.. links.Select(l => (l.NewId, l.OldHoldId, l.Kind == HoldGenerationLinkKind.Changed, l.ToGeneration))];
        }

        return new LinkedHoldChanges(steps.ToLookup(s => s.NewId, s => (s.OldId, s.Changed, s.Generation)));
    }

    /// <summary>The group in parts, each with the holds photographed between the same changes.</summary>
    public IEnumerable<IReadOnlyList<Hold>> Split(IReadOnlyCollection<Hold> group)
    {
        var changes = group.SelectMany(h => ChangesOf(h.Id)).ToHashSet();
        return group.GroupBy(h => changes.Count(c => c <= h.Generation)).Select(part => part.ToList());
    }

    /// <summary>The generations at which the hold, or one it came from, was called changed.</summary>
    private IEnumerable<int> ChangesOf(Guid holdId)
    {
        var seen = new HashSet<Guid> { holdId };
        var open = new Queue<Guid>(seen);
        while (open.TryDequeue(out var id))
        {
            foreach (var step in steps[id])
            {
                if (step.Changed)
                {
                    yield return step.Generation;
                }

                if (step.OldId is { } old && seen.Add(old))
                {
                    open.Enqueue(old);
                }
            }
        }
    }
}
