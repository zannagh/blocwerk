// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Pages.Walls.WallPage;
using Blocwerk.Web.Components.Shared;

namespace Blocwerk.Web.Components.Pages.Walls;

/// <summary>
/// Edit mode and the panel being edited: which one, its holds, and stepping between panels.
/// </summary>
public partial class WallDetail
{
    private WallPanelInfo? _editingPanel;
    private List<Hold> _editingPanelHolds = [];

    // Which of _editingPanelHolds continue an earlier hold, read once per panel load. Brand-new holds
    // are not in here, which is how the editor keeps them out of the changed-holds overlay.
    private HashSet<Guid> _editingPanelCarriedHoldIds = [];
    private Dictionary<Guid, Blocwerk.Core.HoldMoves.CarriedMove?> editingPanelMoves = [];
    private WallPhotoStage? photoStage;
    private WallPhotoEditor? _panelEditor => photoStage?.PanelEditor;
    private bool _confirmingPanelStep;
    private int _pendingPanelStepDelta;

    // Marks the app "busy" while this wall is in edit/alignment mode. Kept in lock-step with
    // _isEditing via SyncEditLease() so every enter/leave transition is covered exactly once.
    private IDisposable? _editLease;

    /// <summary>
    /// Loads the editable working set of full holds for the panel currently being edited on a big
    /// wall. Cloned like <c>_holds</c> is: the photo editor mutates hold coordinates in place while
    /// dragging, so handing it the cached read result would corrupt shared state.
    /// </summary>
    private async Task LoadEditingPanelHolds()
    {
        if (_editingPanel is not { } panel)
        {
            _editingPanelHolds = [];
            _editingPanelCarriedHoldIds = [];
            editingPanelMoves = [];
            return;
        }

        var holds = (await WallPanelService.GetPanelHoldEntitiesAsync(WallId, panel.Id)).Select(h => h.Clone()).ToList();

        // One batched lineage read per panel load. The editor cannot derive this itself: a carried hold
        // is a fresh row at the new generation, indistinguishable on the entity from a brand-new one.
        var moves = await WallPanelService.GetCarriedHoldsAsync(WallId, [.. holds.Select(h => h.Id)]);
        if (_editingPanel?.Id != panel.Id)
        {
            return;      // another panel was picked meanwhile, and its holds are read by who picked it
        }

        // Handed over at once, after the last read: the editor may be edited until then (WallPhotoEditor.SaveMeanwhile.cs).
        _editingPanelHolds = holds;
        editingPanelMoves = moves;
        _editingPanelCarriedHoldIds = [.. moves.Keys];
    }

    /// <summary>
    /// Selects a panel to edit on a big wall and reloads its holds. Used by the panel selector.
    /// </summary>
    private async Task SelectEditingPanel(WallPanelInfo panel)
    {
        _editingPanel = panel;
        await LoadEditingPanelHolds();
    }

    private async Task StepEditingPanel(int delta)
    {
        // Stepping panels reloads fresh holds, so any unsaved edits on the current panel are lost.
        // Guard behind an inline confirm banner (the app's convention) instead of switching silently.
        if (_panelEditor?.HasUnsavedChanges == true)
        {
            _pendingPanelStepDelta = delta;
            _confirmingPanelStep = true;
            return;
        }

        await DoStepEditingPanel(delta);
    }

    private async Task ConfirmPanelStep()
    {
        _confirmingPanelStep = false;
        await DoStepEditingPanel(_pendingPanelStepDelta);
    }

    private void CancelPanelStep()
    {
        _confirmingPanelStep = false;
    }

    private async Task DoStepEditingPanel(int delta)
    {
        if (_editingPanel is null || _livePanels.Count == 0)
        {
            return;
        }

        var idx = _livePanels.FindIndex(p => p.Id == _editingPanel.Id);
        if (idx < 0)
        {
            idx = 0;
        }

        var next = ((idx + delta) % _livePanels.Count + _livePanels.Count) % _livePanels.Count;
        await SelectEditingPanel(_livePanels[next]);
    }

    private async Task ToggleEditing()
    {
        // A page on screen that reloads gets other holds than the editor would work on: entering edit mode waits for
        // it (see RefreshPageAsync).
        if (!_isEditing && DeferEditUntilRefreshed())
        {
            return;
        }

        if (_isEditing && !await MayLeaveEditorAsync())
        {
            return;
        }

        _isEditing = !_isEditing;
        SyncEditLease();

        // Entering edit mode on a big wall: default to the first live panel and load its editable
        // holds so the per-panel editor branch has a non-null selection to render.
        if (_isEditing && _livePanels.Count > 0)
        {
            _editingPanel ??= _livePanels[0];
            await LoadEditingPanelHolds();
        }
    }

    // Single source of truth for the busy lease: acquire when we start editing and don't already
    // hold one (so toggling on twice never double-acquires), release when we stop. Called after
    // every _isEditing change and from Dispose.
    private void SyncEditLease()
    {
        // Never for a disposed page: nothing would ever release it, and it holds every deploy.
        if (_isEditing && !_disposed)
        {
            _editLease ??= EditActivity.BeginWallEdit(WallId, _currentUserId == Guid.Empty ? null : _currentUserId);
        }
        else
        {
            _editLease?.Dispose();
            _editLease = null;
        }

        SyncDeployFlush();
    }
}
