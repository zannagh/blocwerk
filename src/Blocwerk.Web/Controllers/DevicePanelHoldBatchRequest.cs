// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>The hold editor's changes to one panel, saved in this order: added, updated, marked changed, marked unchanged, deleted.</summary>
public sealed class DevicePanelHoldBatchRequest
{
    /// <summary>New holds, each with the app's clientId: a resend of the same clientId adds no second hold.</summary>
    public IReadOnlyList<DevicePanelHoldAdd>? Added { get; set; }

    /// <summary>Changed holds: their whole new state, or only the fields sent (<see cref="DevicePanelHoldUpdate.KeepAbsent"/>).</summary>
    public IReadOnlyList<DevicePanelHoldUpdate>? Updated { get; set; }

    /// <summary>
    /// Holds marked "changed" (their boulders are flagged for review). Another hold is there then, so the pull, squeeze and
    /// product it had are forgotten. Those an update of the same batch sends for it are written again after the mark, unless
    /// that update was stale or refused.
    /// </summary>
    public IReadOnlyList<Guid>? MarkedChanged { get; set; }

    /// <summary>
    /// Holds marked "unchanged", the way back from <see cref="MarkedChanged"/>: their review mark is cleared and historic
    /// boulders whose holds are all fine are restored. A boulder that was only flagged for review stays flagged (the service
    /// restores historic ones). An id may not be in markedChanged too.
    /// </summary>
    public IReadOnlyList<Guid>? MarkedUnchanged { get; set; }

    /// <summary>Holds removed; boulders that lose a hold are retired. An id no hold has any more is done already; another panel's or wall's hold is refused.</summary>
    public IReadOnlyList<Guid>? Deleted { get; set; }

    /// <summary>The refusal for an id in both markedChanged and markedUnchanged.</summary>
    public const string ChangedAndUnchanged = "An id may not be in both markedChanged and markedUnchanged.";

    /// <summary>The refusal for a clientId that is both added and deleted: the deletion would find nothing yet.</summary>
    public const string AddedAndDeleted = "A new hold cannot be added and deleted in one batch.";

    /// <summary>
    /// What repeats in the batch (an id twice in one list, a clientId twice, or an id marked both ways); null when nothing does.
    /// </summary>
    public string? DuplicateProblem()
    {
        var lists = new (string Name, IEnumerable<Guid> Ids)[]
        {
            ("added clientId", (Added ?? []).Select(h => h.ClientId)),
            ("updated", (Updated ?? []).Select(h => h.Id)),
            ("markedChanged", MarkedChanged ?? []),
            ("markedUnchanged", MarkedUnchanged ?? []),
            ("deleted", Deleted ?? []),
        };
        var repeated = lists.FirstOrDefault(l => l.Ids.GroupBy(id => id).Any(g => g.Count() > 1));
        return repeated.Name is not null ? $"Each id may appear once in {repeated.Name}."
            : (MarkedChanged ?? []).Intersect(MarkedUnchanged ?? []).Any() ? ChangedAndUnchanged
            : (Added ?? []).Select(h => h.ClientId).Intersect(Deleted ?? []).Any() ? AddedAndDeleted
            : null;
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
        (Updated ?? []).Select(h => h.Id).Concat(MarkedChanged ?? []).Concat(MarkedUnchanged ?? []);
}
