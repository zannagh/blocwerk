// <copyright file="HoldStackMemo.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Entities;
using Blocwerk.Core.HoldStacks;

namespace Blocwerk.Web.Components.Shared;

/// <summary>
/// The wall editor's stack map and drawing order for one state of its working copy. The editor renders on every
/// state change; rebuilding both for hundreds of holds each time is waste when no hold was added, removed,
/// replaced or put on another one. <see cref="Matches"/> compares the hold objects themselves and their bases,
/// exactly, so a Discard (fresh objects) or a restack always builds them again. A new size alone does not: a hold keeps
/// its place while it is resized or painted.
/// </summary>
internal sealed class HoldStackMemo
{
    private readonly Hold[] holds;
    private readonly Guid?[] bases;

    private HoldStackMemo(Hold[] snapshot, Dictionary<Guid, Guid?> on, List<Hold> order)
    {
        holds = snapshot;
        bases = [.. snapshot.Select(h => h.StackedOnHoldId)];
        On = on;
        Order = order;
    }

    /// <summary>Gets hold id to the id of the hold it sits on.</summary>
    public Dictionary<Guid, Guid?> On { get; }

    /// <summary>Gets the holds back to front (<see cref="HoldStackOrder.BackToFront"/>).</summary>
    public List<Hold> Order { get; }

    /// <summary>Builds both for the holds as they are now.</summary>
    /// <param name="current">The working copy.</param>
    /// <param name="added">Those placed here and not saved yet: in front of the others, the last one on top.</param>
    /// <returns>The memo.</returns>
    public static HoldStackMemo For(IReadOnlyList<Hold> current, IReadOnlyList<Hold> added)
    {
        var on = current.GroupBy(h => h.Id).ToDictionary(g => g.Key, g => g.First().StackedOnHoldId);
        var fresh = added.Select((h, i) => (h.Id, i)).ToDictionary(e => e.Id, e => e.i);

        // Smaller than any size there is, and smaller still the later it was placed.
        double Size(Hold hold) => fresh.TryGetValue(hold.Id, out var place) ? -1 - place : HoldBoxArea.Of(hold);
        var order = HoldStackOrder.BackToFront(current, h => h.Id, h => h.StackedOnHoldId, Size);
        return new HoldStackMemo([.. current], on, order);
    }

    /// <summary>Whether the working copy still has exactly these holds, in this order, on these bases.</summary>
    /// <param name="current">The working copy.</param>
    /// <returns>True when the memo still holds.</returns>
    public bool Matches(IReadOnlyList<Hold> current)
    {
        if (current.Count != holds.Length)
        {
            return false;
        }

        for (int i = 0; i < holds.Length; i++)
        {
            if (!ReferenceEquals(current[i], holds[i]) || current[i].StackedOnHoldId != bases[i])
            {
                return false;
            }
        }

        return true;
    }
}
