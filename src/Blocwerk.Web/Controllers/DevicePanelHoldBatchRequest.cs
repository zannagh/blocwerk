// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>The hold editor's changes to one panel, saved in this order: added, updated, marked changed, deleted.</summary>
public sealed class DevicePanelHoldBatchRequest
{
    /// <summary>New holds, each with the app's clientId: a resend of the same clientId adds no second hold.</summary>
    public IReadOnlyList<DevicePanelHoldAdd>? Added { get; set; }

    /// <summary>Changed holds: their whole new state, or only the fields sent (<see cref="DevicePanelHoldUpdate.KeepAbsent"/>).</summary>
    public IReadOnlyList<DevicePanelHoldUpdate>? Updated { get; set; }

    /// <summary>Holds marked "changed" (their boulders are flagged for review).</summary>
    public IReadOnlyList<Guid>? MarkedChanged { get; set; }

    /// <summary>Holds removed; boulders that lose a hold are retired. An id no hold has any more is done already; another panel's or wall's hold is refused.</summary>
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

    /// <summary>The refusal for an update that sends only part of the position (see <see cref="DevicePanelHoldUpdate.KeepAbsent"/>).</summary>
    public const string SplitGeometry = "With keepAbsent, send x, y and radius together, or none of them.";

    /// <summary>The refusal for added holds that sit on each other.</summary>
    public const string BasesInACircle = "Added holds cannot sit on each other in a circle.";

    /// <summary>What is wrong with an update's fields, or with what the added holds sit on; null when nothing is.</summary>
    public string? FieldProblem() =>
        (Updated ?? []).Any(h => h.SplitsGeometry()) ? SplitGeometry
        : DevicePanelHoldAddOrder.BasesFirst(Added ?? []) is null ? BasesInACircle
        : null;

    /// <summary>The saved holds the added ones are to sit on (or a clientId this batch does not have).</summary>
    public IEnumerable<Guid> BasesOfAdded() =>
        (Added ?? []).Select(h => h.ChosenBase).OfType<Guid>().Except((Added ?? []).Select(h => h.ClientId));

    /// <summary>The existing holds the batch changes, which must be live (deleted ids that are gone are done instead).</summary>
    public IEnumerable<Guid> NamedHoldIds() =>
        (Updated ?? []).Select(h => h.Id).Concat(MarkedChanged ?? []);
}
