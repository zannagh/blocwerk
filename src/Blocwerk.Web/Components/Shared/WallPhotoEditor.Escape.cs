// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Shared;

/// <summary>Escape in the wall editor: it takes back the step that is begun, and never what is waiting to be saved.</summary>
public partial class WallPhotoEditor
{
    /// <summary>
    /// True while Escape has something to unwind. Kept next to <see cref="CancelSubMode"/> so the
    /// declaration and the action can never drift apart.
    /// </summary>
    private bool HasCancellableSubMode()
        => CanEdit
           && (phoneMenu is not null
               || (layersOpen && HasPhoneFace)
               || _namingHoldId.HasValue
               || _makeActualVirtualId != null
               || _makeActualTargetId != null
               || _joinSurvivorId != null
               || _joinDuplicateId != null
               || _markUnchangedHoldId.HasValue
               || _markChangedHoldId.HasValue
               || pendingDeleteHoldId.HasValue
               || HasMergeSplitSubMode
               || pullHoldId.HasValue
               || (_mode == HoldTouchupTool.ShapeTilt && _shapeTiltHoldId.HasValue));

    /// <summary>
    /// Escape cancels the active sub-mode and NOTHING else.
    /// </summary>
    /// <remarks>
    /// It deliberately never discards staged work. This scope is registered globally for the whole
    /// page whenever <see cref="CanEdit"/> is set, so Escape fires wherever the user happens to be
    /// — including on WallDetail's plain-markup "switch anyway?" prompt, which is not a Modal and
    /// therefore not covered by the dispatcher's takeover guard. Dismissing a prompt with Escape is
    /// a universal reflex; making that reflex throw away every pending hold edit is indefensible.
    /// Discarding stays a deliberate click on the labelled button, exactly as the wall-update wizard
    /// refused the same binding for the same reason.
    /// </remarks>
    private bool TryEscape(string key)
    {
        if (key != "Escape" || !CanEdit)
        {
            return false;
        }

        // Swallowed either way, so a stray Escape never falls through to another scope.
        CancelSubMode();
        return true;
    }

    /// <summary>
    /// Unwinds one level: the innermost pending sub-mode, in the order they can be entered.
    /// </summary>
    private void CancelSubMode()
    {
        if (phoneMenu is not null || (layersOpen && HasPhoneFace))
        {
            (phoneMenu, layersOpen) = (null, false);
            return;
        }

        if (_namingHoldId.HasValue)
        {
            _namingHoldId = null;
            return;
        }

        if (_makeActualVirtualId != null || _makeActualTargetId != null)
        {
            CancelMakeActual();
            return;
        }

        if (_joinSurvivorId != null || _joinDuplicateId != null)
        {
            CancelJoinVirtual();
            return;
        }

        if (_markUnchangedHoldId.HasValue)
        {
            _markUnchangedHoldId = null;
            return;
        }

        if (_markChangedHoldId.HasValue)
        {
            _markChangedHoldId = null;
            return;
        }

        if (pendingDeleteHoldId.HasValue)
        {
            pendingDeleteHoldId = null;
            return;
        }

        if (pullHoldId.HasValue)
        {
            pullHoldId = null;
            squeezeHint = null;
            return;
        }

        if (CancelMergeSplitSubMode())
        {
            return;
        }

        if (_mode == HoldTouchupTool.ShapeTilt && _shapeTiltHoldId.HasValue)
        {
            ResetShapeTilt();
            _shapeTiltHoldId = null;
            ClearShapeTiltSnapshot();
        }
    }
}
