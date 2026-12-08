// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>The hold editor's changes to one panel, saved in this order: added, updated, marked changed, deleted.</summary>
public sealed class DevicePanelHoldBatchRequest
{
    /// <summary>New holds.</summary>
    public IReadOnlyList<DevicePanelHoldAdd>? Added { get; set; }

    /// <summary>Changed holds, with their whole new state.</summary>
    public IReadOnlyList<DevicePanelHoldUpdate>? Updated { get; set; }

    /// <summary>Holds marked "changed" (their boulders are flagged for review).</summary>
    public IReadOnlyList<Guid>? MarkedChanged { get; set; }

    /// <summary>Holds removed; boulders that lose a hold are retired.</summary>
    public IReadOnlyList<Guid>? Deleted { get; set; }

    /// <summary>What repeats in the batch (an id twice in one list, or a clientId twice); null when nothing does.</summary>
    public string? DuplicateProblem()
    {
        var lists = new (string Name, IEnumerable<Guid> Ids)[]
        {
            ("added clientId", (Added ?? []).Select(h => h.ClientId)),
            ("updated", (Updated ?? []).Select(h => h.Id)),
            ("markedChanged", MarkedChanged ?? []),
            ("deleted", Deleted ?? []),
        };
        var repeated = lists.FirstOrDefault(l => l.Ids.GroupBy(id => id).Any(g => g.Count() > 1));
        return repeated.Name is null ? null : $"Each id may appear once in {repeated.Name}.";
    }

    /// <summary>Every existing hold the batch names.</summary>
    public IEnumerable<Guid> NamedHoldIds() =>
        (Updated ?? []).Select(h => h.Id).Concat(MarkedChanged ?? []).Concat(Deleted ?? []);
}
