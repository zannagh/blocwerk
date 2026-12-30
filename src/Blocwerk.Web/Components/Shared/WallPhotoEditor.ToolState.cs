// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Web.Components.Shared;

/// <summary>Changing the tool, and what is waiting to be saved: the copy to go back to, and Discard.</summary>
public partial class WallPhotoEditor
{
    // Returns a CSS class, never an inline cursor: an inline style on .photo-viewport is rewritten
    // wholesale by Blazor on a tool switch and takes viewport.js's inline touch-action/--fit-aspect/
    // --crop-scale/aspect-ratio with it, which makes the view pan on its own. See components.css.
    private string CursorClassForMode() => _mode switch
    {
        HoldTouchupTool.Delete => "bw-cursor-crosshair",
        HoldTouchupTool.Add => "bw-cursor-crosshair",
        HoldTouchupTool.Name => "bw-cursor-help",
        HoldTouchupTool.ShapeTilt => "bw-cursor-pointer",
        HoldTouchupTool.Pull => "bw-cursor-crosshair",
        HoldTouchupTool.MakeActual => "bw-cursor-pointer",
        HoldTouchupTool.JoinVirtual => "bw-cursor-pointer",
        HoldTouchupTool.MarkUnchanged => "bw-cursor-pointer",
        HoldTouchupTool.MarkChanged => "bw-cursor-pointer",
        HoldTouchupTool.MergeHolds or HoldTouchupTool.SplitHold => MergeSplitCursor!,
        _ => "bw-cursor-default"
    };

    /// <summary>
    /// Picks a tool through the toolbar's own state and drops the previous tool's working state.
    /// The keyboard shortcuts come through here, so keys and clicks write the SAME object.
    /// </summary>
    private void SetMode(HoldTouchupTool mode)
    {
        tools.SetTool(mode);
        ClearToolState(mode);
        HoldTheOnlyOne(mode);

        // The tool is part of the member's view preference, so reopening the editor comes back to
        // the tool they were working in. Fire-and-forget through the renderer: SetMode is called
        // from sync event handlers all over the toolbar, and the write is already a no-op when
        // nothing changed, so there is nothing here worth making every caller await.
        _ = InvokeAsync(SaveViewPreferenceAsync);
    }

    /// <summary>
    /// The per-tool working state this component owns (which hold is being named, the pending merge,
    /// …). It is deliberately NOT in the toolbar: it is wall state, and handing the toolbar a
    /// reference to this component to reach it is exactly what sank the previous two extractions.
    /// </summary>
    private void ClearToolState(HoldTouchupTool mode)
    {
        _showUsage = false;
        _usageHoldId = null;
        _holdUsage = null;
        pendingDeleteHoldId = null;
        if (mode != HoldTouchupTool.ShapeTilt)
        {
            _shapeTiltHoldId = null;
            ClearShapeTiltSnapshot();
        }
        if (mode != HoldTouchupTool.Move) _selectedHoldId = null;
        if (mode != HoldTouchupTool.Pull)
        {
            pullHoldId = null;
            squeezePress = null;
        }
        CancelStackPick();
        if (mode != HoldTouchupTool.Shape) ShapeEditHoldId = null;
        if (mode != HoldTouchupTool.Name) _namingHoldId = null;
        if (mode != HoldTouchupTool.MakeActual)
        {
            _makeActualVirtualId = null;
            _makeActualTargetId = null;
        }
        if (mode != HoldTouchupTool.JoinVirtual)
        {
            _joinSurvivorId = null;
            _joinDuplicateId = null;
        }
        if (mode != HoldTouchupTool.MarkUnchanged)
        {
            _markUnchangedHoldId = null;
        }
        if (mode != HoldTouchupTool.MarkChanged)
        {
            _markChangedHoldId = null;
        }
        ClearMergeSplitState(mode);
    }

    // Called before something changes, and once at the start of a drag: the change is then a step of the history.
    // A slider says so: it changes something again and again on its way, which is one step.
    private void TakeSnapshot(bool slider = false)
    {
        EnsureSnapshot();
        OpenHistoryStep(slider);
    }

    private void EnsureSnapshot() => _snapshotHolds ??= Holds.Select(h => h.Clone()).ToList();

    // The page may hand in newer holds than the copy was made of. A hold with nothing pending is as the page has it.
    private void RenewBeforeImage()
    {
        if (_snapshotHolds is not { } old)
        {
            return;
        }

        var before = old.DistinctBy(h => h.Id).ToDictionary(h => h.Id);
        var added = _addedHolds.Select(h => h.Id).ToHashSet();
        _snapshotHolds =
        [
            .. Holds.Where(h => !added.Contains(h.Id))
                .Select(h => _updatedHoldIds.Contains(h.Id) && before.TryGetValue(h.Id, out var was) ? was : CloneAsUnpicked(h)),
            .. old.Where(h => _deletedHoldIds.Contains(h.Id) && Holds.All(shown => shown.Id != h.Id)),
        ];
    }

    private void TrackUpdate(Hold hold)
    {
        EnsureSnapshot();      // not TakeSnapshot: the edit is under way, and this must not cut it in two
        if (!_addedHolds.Contains(hold))
            _updatedHoldIds.Add(hold.Id);
    }

    private void DiscardChanges()
    {
        if (_isSavingBatch)
        {
            return;      // what is on its way cannot be taken back
        }

        if (_snapshotHolds != null)
        {
            Holds.Clear();
            Holds.AddRange(_snapshotHolds);
        }

        _addedHolds.Clear();
        _updatedHoldIds.Clear();
        circleResetIds.Clear();
        restackedIds.Clear();
        _deletedHoldIds.Clear();
        _markChangedHoldIds.Clear();
        setBeforeMark.Clear();
        handChoices.Clear();
        _snapshotHolds = null;
        _selectedHoldId = null;
        EndHistory();
    }

    private async Task OnRedetect() { _isDetecting = true; StateHasChanged(); await OnRedetectRequested.InvokeAsync(); _isDetecting = false; }
}
