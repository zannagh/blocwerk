// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Web.Components.Shared.HoldHistory;
using Blocwerk.Web.Components.Shared.Toolbar;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Shared;

/// <summary>
/// Undo and redo of the working copy (<see cref="WallEditHistory"/>). An edit only says that it is about to change
/// something (<see cref="TakeSnapshot"/>); what changed is found by comparing, once it has.
/// </summary>
public partial class WallPhotoEditor
{
    private WallEditHistory? editHistory;

    [Inject]
    private IServiceProvider HistoryServices { get; set; } = default!;

    private WallEditHistory EditHistory =>
        editHistory ??= new WallEditHistory(HistoryServices.GetService(typeof(TimeProvider)) as TimeProvider ?? TimeProvider.System);

    /// <summary>The six lists themselves, not a copy.</summary>
    internal EditLists EditLists => new(_addedHolds, _updatedHoldIds, _deletedHoldIds, _markChangedHoldIds, circleResetIds, restackedIds);

    /// <summary>Whether there is a step to take back now.</summary>
    internal bool CanUndo
    {
        get
        {
            CloseHistoryStep();
            return CanMoveInHistory && EditHistory.CanUndo;
        }
    }

    /// <summary>Whether there is a step to do again now.</summary>
    internal bool CanRedo
    {
        get
        {
            CloseHistoryStep();
            return CanMoveInHistory && EditHistory.CanRedo;
        }
    }

    // Not under a save, which would forget as sent what is no longer here; not under a drag.
    private bool CanMoveInHistory => CanEdit && !_isSavingBatch && !HandleDragActive;

    /// <summary>Takes the last edit back.</summary>
    /// <returns>The edit, or null when there was none.</returns>
    internal WallEditStep? UndoEdit() => CanUndo ? AfterHistoryMove(EditHistory.Undo(Holds, EditLists)) : null;

    /// <summary>Does the edit taken back last again.</summary>
    /// <returns>The edit, or null when there was none.</returns>
    internal WallEditStep? RedoEdit() => CanRedo ? AfterHistoryMove(EditHistory.Redo(Holds, EditLists)) : null;

    // Only the new face has undo and redo: today's editor records nothing.
    private void OpenHistoryStep(bool slider = false)
    {
        if (HasNewFace)
        {
            CloseHistoryStep();
            EditHistory.Open(Holds, _snapshotHolds ?? [], EditLists, slider);
        }
    }

    // A drag the server follows is one step: it stays open until the handle is let go.
    private void CloseHistoryStep()
    {
        if (!HandleDragActive)
        {
            editHistory?.Close(Holds, EditLists);
        }
    }

    /// <summary>What was saved, discarded or written at once cannot be taken back.</summary>
    private void EndHistory()
    {
        editHistory?.Clear();
        if (_pendingChanges == 0)
        {
            // A copy from before would bring back old holds on a later Discard.
            _snapshotHolds = null;
        }
    }

    private void EndHistoryIfHoldsWereReplaced()
    {
        CloseHistoryStep();
        if (editHistory?.Matches(Holds) == false)
        {
            EndHistory();
        }
    }

    /// <summary>Lets go of what undo or redo has made stale.</summary>
    private WallEditStep? AfterHistoryMove(WallEditStep? step)
    {
        handChoices.Drop(step?.Changes ?? []);
        stackMemo = null;
        pendingDeleteHoldId = null;
        squeezePress = null;
        _selectedHoldId = StillThere(_selectedHoldId);
        _selectedRadius = HoldById(_selectedHoldId)?.Radius ?? _selectedRadius;
        ShapeEditHoldId = StillThere(ShapeEditHoldId);
        _namingHoldId = StillThere(_namingHoldId);
        _nameInput = HoldById(_namingHoldId)?.Name ?? string.Empty;
        _usageHoldId = StillThere(_usageHoldId);
        pullHoldId = StillThere(pullHoldId);
        LetGoOfToolPicks();
        ResetTiltPick();
        LetRoundAgain(stillPicked: ShapeEditHoldId);
        StateHasChanged();
        return step;
    }

    private void LetGoOfToolPicks()
    {
        _markChangedHoldId = StillThere(_markChangedHoldId);
        _markUnchangedHoldId = StillThere(_markUnchangedHoldId);
        _makeActualVirtualId = StillThere(_makeActualVirtualId);
        _makeActualTargetId = StillThere(_makeActualTargetId);
        _joinSurvivorId = StillThere(_joinSurvivorId);
        _joinDuplicateId = StillThere(_joinDuplicateId);
        if (stackPickHoldId != StillThere(stackPickHoldId))
        {
            CancelStackPick();
        }

        if (new[] { splitTool.HoldId, mergeTool.FirstId, mergeTool.SecondId }.Any(id => id != StillThere(id)))
        {
            ClearMergeSplitState(HoldTouchupTool.None);
        }
    }

    private Guid? StillThere(Guid? id) => HoldById(id) is null ? null : id;

    // The tilt starts again from the outline as it is now.
    private void ResetTiltPick()
    {
        ClearShapeTiltSnapshot();
        if (HoldById(_shapeTiltHoldId) is { ShapePoints: not null } tilted)
        {
            CaptureShapeTiltSnapshot(tilted);
            _shapeTiltAngleX = _shapeTiltAngleY = 0;
        }
        else
        {
            _shapeTiltHoldId = null;
        }
    }
}
