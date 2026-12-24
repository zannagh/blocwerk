// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Web.Components.Shared.HoldHistory;

/// <summary>
/// The working copy as the history last saw it: a clone of every hold, never changed, only replaced. The clones are
/// shared with Discard's copy and with the steps, so only changed holds cost memory.
/// </summary>
internal sealed class KnownHolds
{
    private Dictionary<Guid, (Hold Live, Hold State)> entries = [];
    private List<Hold> order = [];
    private EditLists lists;

    private KnownHolds(EditLists lists) => this.lists = lists.Copy();

    /// <summary>The working copy now; a clone of <paramref name="snapshot"/> is taken over where it is still right.</summary>
    public static KnownHolds Of(List<Hold> holds, List<Hold> snapshot, EditLists lists)
    {
        var clones = new Dictionary<Guid, Hold>(snapshot.Count);
        snapshot.ForEach(h => clones[h.Id] = h);
        var known = new KnownHolds(lists) { order = [.. holds] };
        foreach (var hold in holds)
        {
            var shared = clones.TryGetValue(hold.Id, out var clone) && HoldFields.Same(clone, hold) ? clone : hold.Clone();
            known.entries[hold.Id] = (hold, shared);
        }

        return known;
    }

    /// <summary>Compares the working copy with what was seen last and remembers it; null when nothing differs.</summary>
    public WallEditStep? Advance(List<Hold> holds, EditLists current)
    {
        var changes = new List<HoldChange>();
        var seen = new Dictionary<Guid, (Hold Live, Hold State)>(holds.Count);
        for (var i = 0; i < holds.Count; i++)
        {
            var hold = holds[i];
            var existed = entries.Remove(hold.Id, out var before);
            var state = existed && HoldFields.Same(before.State, hold) ? before.State : hold.Clone();
            if (!existed || !ReferenceEquals(state, before.State))
            {
                changes.Add(new HoldChange(hold, existed ? before.State : null, state, i));
            }

            seen[hold.Id] = (hold, state);
        }

        changes.AddRange(entries.Values.Select(e => new HoldChange(e.Live, e.State, null, order.IndexOf(e.Live))));
        entries = seen;
        order = [.. holds];
        var step = new WallEditStep(changes, lists, current.Copy());
        lists = step.After;
        return step.IsEmpty ? null : step;
    }

    /// <summary>Takes the hold as it is now as known: a change that is no edit.</summary>
    public void Accept(Hold hold)
    {
        if (entries.ContainsKey(hold.Id))
        {
            entries[hold.Id] = (hold, hold.Clone());
        }
    }

    /// <summary>Whether these are the hold objects seen last, none more and none less.</summary>
    public bool Matches(List<Hold> holds) =>
        holds.Count == entries.Count && holds.All(h => entries.TryGetValue(h.Id, out var e) && ReferenceEquals(e.Live, h));
}
