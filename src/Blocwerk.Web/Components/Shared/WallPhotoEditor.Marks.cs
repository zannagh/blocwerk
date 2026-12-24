// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Web.Components.Shared;

/// <summary>Marking holds as changed or unchanged, and the counts on the toolbar's marks.</summary>
public partial class WallPhotoEditor
{
    /// <summary>
    /// True for a hold that first appeared in the current generation and was never on the wall
    /// before. Such a hold is kept out of the changed-holds overlay: there is no previous-generation
    /// state to compare it against, so "did this change?" is not a question the reviewer can answer
    /// about it — it is simply new.
    /// </summary>
    /// <remarks>
    /// Two sources of evidence, because no field on the loaded hold carries the answer: generations are
    /// immutable, so a hold carried forward gets a FRESH row at the new generation and its
    /// <see cref="Hold.Generation"/> looks exactly like a brand-new hold's (see
    /// <see cref="HoldGenerationLink"/>).
    /// <list type="bullet">
    /// <item><see cref="CarriedHoldIds"/> — the server-side lineage for this panel: a hold that is not
    /// in it has no predecessor and is therefore new.</item>
    /// <item><c>_addedHolds</c> — the holds THIS editor session placed, which have no lineage row yet
    /// because they have not been saved.</item>
    /// </list>
    /// The non-empty guard on the lineage set is essential, not defensive: a wall that has never been
    /// through a big update has NO lineage at all, so a bare "no predecessor =&gt; new" rule would call
    /// every hold on it new and silently swallow the reviewer's own explicit Mark-as-changed verdict.
    /// An empty set therefore means "this panel has no generation history" — exclude nothing.
    /// </remarks>
    private bool IsNewThisGeneration(Hold h) =>
        (CarriedHoldIds.Count > 0 && !CarriedHoldIds.Contains(h.Id))
        || _addedHolds.Any(a => a.Id == h.Id);

    private async Task MarkSelectedModified(Guid holdId)
    {
        EndHistory();
        await OnMarkHoldModified.InvokeAsync(holdId);
    }

    /// <summary>
    /// Drafts (or takes back) the "this hold physically changed" verdict for one hold. Nothing
    /// reaches the server until the save, so it can be toggled freely alongside a move or a resize.
    /// </summary>
    private async Task ToggleMarkChangedAsync(Guid holdId)
    {
        OpenHistoryStep();      // no copy for Discard: a mark changes no hold
        if (!_markChangedHoldIds.Remove(holdId))
        {
            _markChangedHoldIds.Add(holdId);
            await EnsureHoldUsageAsync();
        }
    }

    private async Task MarkSelectedUnchanged(Guid holdId)
    {
        EndHistory();
        await OnRestoreUnchangedHold.InvokeAsync(holdId);
    }

    // ---- Changed overlay ---------------------------------------------------
    // Holds flagged for review on this panel (the change-review overlay's count). Holds that are new this
    // generation are skipped, for the same reason the overlay skips them: with no previous state on the
    // wall there is nothing for the reviewer to compare, so counting them here would make the badge
    // promise work that the overlay does not show.
    private int ReviewChangedCount => Holds.Count(h => h.NeedsReview && !IsNewThisGeneration(h));

    // Holds still missing information the owner has to supply (the "?" overlay's count). Counted
    // under the ACTIVE criteria while the overlay is on, and under the default (colour) while it is
    // off, so the badge still tells the owner there is something to find.
    private int IncompleteCount => HoldCompleteness.CountIncomplete(
        Holds, MarkedCriteria == HoldCompletenessCriteria.None ? HoldCompleteness.Default : MarkedCriteria);

    /// <summary>The holds whose dot is loud. In the new face none: it has a highlight for them.</summary>
    private HoldCompletenessCriteria MarkedCriteria => HasNewFace ? HoldCompletenessCriteria.None : _incompleteCriteria;

    // Holds whose colour is only the detection's suggestion (the "?" marks). The toggle carries the
    // count whether the marks are shown or hidden, so hiding them never hides that there is
    // something left to confirm.
    private int SuggestedCount => Holds.Count(SuggestedColorBadge.Shows);

    private string? SuggestedBadge => SuggestedCount > 0
        ? SuggestedCount.ToString(System.Globalization.CultureInfo.InvariantCulture)
        : null;

    // One wording for the toggle, the count badge and the help page, so none of them can overstate
    // what the overlay is able to detect.
    private string IncompleteHint => HasNewFace ? "Holds without a colour. The key I highlights them." : HoldCompleteness.Describe(_incompleteCriteria);

    // Off -> colour -> colour + grip type -> off.
    private void CycleIncompleteCriteria()
    {
        _incompleteCriteria = HoldCompleteness.Next(_incompleteCriteria);
    }

    /// <summary>
    /// The MarkChanged tool's confirm: flag the hold, and with it every non-archived boulder using
    /// it, for review. Server-side and immediate, so the pick is dropped first.
    /// </summary>
    private async Task ConfirmMarkChanged(Guid holdId)
    {
        _markChangedHoldId = null;
        EndHistory();
        await OnMarkHoldModified.InvokeAsync(holdId);
    }

    private async Task RestoreUnchangedBoulders(Guid holdId)
    {
        _markUnchangedHoldId = null;
        EndHistory();
        await OnRestoreUnchangedHold.InvokeAsync(holdId);
    }
}
