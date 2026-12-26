// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;

namespace Blocwerk.Web.Components.Shared;

/// <summary>What became of one save of the wall editor, hold by hold.</summary>
internal sealed class HoldBatchOutcome
{
    /// <summary>Holds with a change that somebody else had removed.</summary>
    public HashSet<Guid> Gone { get; } = [];

    /// <summary>Of those, the ones that were changed or marked here, not only deleted.</summary>
    public HashSet<Guid> GoneWithChange { get; } = [];

    /// <summary>New holds that were not saved.</summary>
    public HashSet<Guid> NotAdded { get; } = [];

    /// <summary>Changed holds that were not saved.</summary>
    public HashSet<Guid> NotUpdated { get; } = [];

    /// <summary>Holds that were not marked as changed.</summary>
    public HashSet<Guid> NotMarked { get; } = [];

    /// <summary>The holds that were marked as changed, each with what was to be written again after the mark.</summary>
    public Dictionary<Guid, HoldEdit?> Marked { get; } = [];

    /// <summary>
    /// The marked holds as the mark left them, before anything was written again: a first mark forgets the pull, squeeze
    /// and product, a later one keeps them.
    /// </summary>
    public Dictionary<Guid, Hold> StoredByMark { get; } = [];

    /// <summary>Holds that were not deleted.</summary>
    public HashSet<Guid> NotDeleted { get; } = [];

    /// <summary>The boulders the deletions retired.</summary>
    public List<RetiredBoulder> Retired { get; } = [];

    /// <summary>How many new, changed and deleted holds were saved.</summary>
    public int Saved { get; set; }

    /// <summary>Why something was not saved, where there is a sentence for the user.</summary>
    public string? Reason { get; set; }

    /// <summary>How many changes are still to be saved.</summary>
    public int Left => NotAdded.Count + NotUpdated.Count + NotMarked.Count + NotDeleted.Count;

    /// <summary>True when everything was saved.</summary>
    public bool Complete => Left == 0 && Gone.Count == 0;

    /// <summary>
    /// The holds as they are on the server (<paramref name="stored"/>), with what is still to be saved of the editor's
    /// (<paramref name="edited"/>). Nothing sits on a hold that is gone.
    /// </summary>
    public List<Hold> Merge(List<Hold> edited, IEnumerable<Hold> stored)
    {
        var kept = edited.Where(h => NotUpdated.Contains(h.Id)).ToDictionary(h => h.Id);
        var merged = stored.Where(h => !NotDeleted.Contains(h.Id)).Select(h => kept.GetValueOrDefault(h.Id, h)).ToList();
        merged.AddRange(edited.Where(h => NotAdded.Contains(h.Id)));
        var there = merged.Select(h => h.Id).ToHashSet();
        foreach (var hold in merged.Where(h => h.StackedOnHoldId is { } on && !there.Contains(on) && !NotDeleted.Contains(on)))
        {
            hold.StackedOnHoldId = null;
        }

        return merged;
    }
}
