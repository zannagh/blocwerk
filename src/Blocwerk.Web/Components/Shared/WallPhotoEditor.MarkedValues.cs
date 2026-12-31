// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Shared.HoldTools;

namespace Blocwerk.Web.Components.Shared;

/// <summary>The pull, squeeze and product set on a hold that is also marked changed: the mark must not lose them.</summary>
public partial class WallPhotoEditor
{
    // What was set on holds whose mark is still pending although the hold itself is saved (the mark failed, or was
    // left for later). Only which of the three: the values are read from the hold.
    private readonly Dictionary<Guid, HoldEdit> setBeforeMark = [];

    /// <summary>For each hold with a pending mark, what was set on it here, as the edit to write after the mark.</summary>
    private List<(Hold Hold, HoldEdit Edit)> SetOnMarkedHolds() =>
    [
        .. Holds.Where(h => _markChangedHoldIds.Contains(h.Id))
            .Select(h => (Hold: h, Edit: SetOn(h)))
            .Where(s => s.Edit is not null)
            .Select(s => (s.Hold, s.Edit!)),
    ];

    // A new hold: all it has. Another: what a pending change made differ from before it. A cleared value is null and
    // so not written: it stays cleared.
    private HoldEdit? SetOn(Hold hold)
    {
        var added = _addedHolds.Contains(hold);
        var before = !added && _updatedHoldIds.Contains(hold.Id) ? _snapshotHolds?.FirstOrDefault(h => h.Id == hold.Id) : null;
        var kept = setBeforeMark.GetValueOrDefault(hold.Id);
        var pull = added || kept?.Pull.HasValue == true || (before is not null && (before.PullDx, before.PullDy) != (hold.PullDx, hold.PullDy));
        var product = added || kept?.Product.HasValue == true || (before is not null && (before.HoldProductId != hold.HoldProductId
            || (hold.SetMemberId is not null && before.SetMemberId != hold.SetMemberId) || (hold.Mount is not null && before.Mount != hold.Mount)));
        var squeeze = added || kept?.Squeeze.HasValue == true
            || (before is not null && (before.SqueezeDx, before.SqueezeDy) != (hold.SqueezeDx, hold.SqueezeDy));
        var edit = HoldEditAfterChange.Of(
            pull ? hold.GetPull() : null, product ? hold.HoldProductId : null, squeeze ? hold.GetSqueeze() : null, hold.SetMemberId, hold.Mount);

        // A kept suggestion stays one until the mark has landed, also when the hold itself was saved before.
        var suggested = (before is not null && HoldPullSuggestion.WasKept(before, hold))
            || (kept is { PullWasSuggested: true } && HoldPullSuggestion.SameWay(kept.Pull.Value, hold.GetPull()));
        return edit is null ? null : edit with { PullWasSuggested = edit.Pull.HasValue && suggested };
    }

    /// <summary>
    /// Gives the editor's holds, and what Discard goes back to, the pull, squeeze and product the landed marks left: a
    /// hold must show what is stored, not values the mark has dropped. The first mark forgets them, a later one keeps
    /// them. What was set here stays, as it was sent.
    /// </summary>
    private void ShowAsStored(HoldBatchOutcome outcome, HoldsAsSent asSent)
    {
        foreach (var (id, again) in outcome.Marked)
        {
            var stored = outcome.StoredByMark.GetValueOrDefault(id);
            foreach (var copy in Holds.Concat(_snapshotHolds ?? []).Where(h => h.Id == id))
            {
                Show(copy, stored?.GetPull(), stored?.GetSqueeze(), stored?.HoldProductId);
                (copy.SetMemberId, copy.Mount) = (stored?.SetMemberId, stored?.Mount);
            }

            foreach (var hold in new[] { HoldById(id), asSent.Find(id) }.OfType<Hold>())
            {
                Show(
                    hold,
                    again is null ? stored?.GetPull() : again.Pull.Or(stored?.GetPull()),
                    again is null ? stored?.GetSqueeze() : again.Squeeze.Or(stored?.GetSqueeze()),
                    again is null ? stored?.HoldProductId : again.Product.Or(stored?.HoldProductId));
                (hold.SetMemberId, hold.Mount) = again is null
                    ? (stored?.SetMemberId, stored?.Mount)
                    : (again.SetMember.Or(stored?.SetMemberId), again.Mount.Or(stored?.Mount));
            }
        }
    }

    private static void Show(Hold hold, ShapePoint? pull, ShapePoint? squeeze, Guid? product)
    {
        hold.SetPull(pull);
        hold.SetSqueeze(squeeze);
        hold.HoldProductId = product;
    }

    private void RememberSetBeforeMarks(List<(Hold Hold, HoldEdit Edit)> set)
    {
        setBeforeMark.Clear();
        foreach (var (hold, edit) in set.Where(s => _markChangedHoldIds.Contains(s.Hold.Id)))
        {
            setBeforeMark[hold.Id] = edit;
        }
    }
}
