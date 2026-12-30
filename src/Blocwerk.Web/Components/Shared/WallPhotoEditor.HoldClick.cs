// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Microsoft.AspNetCore.Components.Web;

namespace Blocwerk.Web.Components.Shared;

/// <summary>What a tap on a hold does with each tool.</summary>
public partial class WallPhotoEditor
{
    /// <summary>The Pull tool's hold, or without a tool the tapped one: under a highlight their names stay too.</summary>
    private bool IsNameAskedFor(Hold hold) =>
        pullHoldId == hold.Id || (_mode == HoldTouchupTool.None && _revealNameHoldId == hold.Id);

    private async Task OnHoldClick(Hold hold, MouseEventArgs e)
    {
        if (CloseMenuFromPhoto())
        {
            return;
        }

        // A hold is waiting for the hold it sits on: this tap names it.
        if (TryPickBase(hold))
        {
            return;
        }

        // The Pull tool routes every tap itself: while a hold is chosen, a tap on another hold aims the chosen one.
        if (_mode == HoldTouchupTool.Pull && !_showUsage)
        {
            await OnPullTapAsync(hold, e);
            return;
        }

        // Tapping a hold reveals its name even when the labels are hidden.
        _revealNameHoldId = _revealNameHoldId == hold.Id ? null : hold.Id;

        // The usage toggle parks the tool while it is on, so a tap means "what uses this hold?"
        // and nothing else — the same exclusivity the old Usage mode had, without being a mode.
        if (_showUsage)
        {
            _usageHoldId = _usageHoldId == hold.Id ? null : hold.Id;
            return;
        }

        if (ChangesModel(_mode))
        {
            await RefreshHoldUsageAsync();
        }

        switch (_mode)
        {
            case HoldTouchupTool.Paint:
                TakeSnapshot();
                hold.Color = _paintColor;
                hold.ProposedColor = null;
                SyncMaterialToColor(hold);
                handChoices.Note(hold, nameof(Hold.Color));
                _updatedHoldIds.Add(hold.Id);
                return;
            case HoldTouchupTool.Pipette:
                // First tap fills the buffer; every tap after it stamps. Both go through HoldStamp, so
                // what is drawn here and what SaveChanges sends are the same payload.
                if (tools.Stamp is not { } stamp)
                {
                    tools.PickStamp(hold);
                    return;
                }

                TakeSnapshot();
                if (stamp.ApplyTo(hold))
                {
                    handChoices.Note(hold, StampedFields(stamp, hold));
                    _updatedHoldIds.Add(hold.Id);
                }

                return;
            case HoldTouchupTool.Delete:
                await RequestDeleteAsync(hold.Id);
                return;
            case HoldTouchupTool.Shape:
                BeginShapeEdit(hold);
                return;
            case HoldTouchupTool.Name:
                _namingHoldId = hold.Id;
                _nameInput = hold.Name ?? string.Empty;
                return;
            case HoldTouchupTool.Move:
                _selectedHoldId = hold.Id;
                _selectedRadius = hold.Radius;
                return;
            case HoldTouchupTool.MakeActual:
                HandleMakeActualClick(hold);
                return;
            case HoldTouchupTool.JoinVirtual:
                HandleJoinVirtualClick(hold);
                return;
            case HoldTouchupTool.MarkUnchanged:
                _markUnchangedHoldId = _markUnchangedHoldId == hold.Id ? null : hold.Id;
                return;
            case HoldTouchupTool.MarkChanged:
                _markChangedHoldId = _markChangedHoldId == hold.Id ? null : hold.Id;
                return;
            case HoldTouchupTool.ShapeTilt:
                BeginShapeTilt(hold);
                return;
            case HoldTouchupTool.MergeHolds or HoldTouchupTool.SplitHold:
                await OnMergeSplitHoldClickAsync(hold);
                return;
        }
    }

    private void BeginShapeEdit(Hold hold)
    {
        _shapeEditHoldId = hold.Id;
        if (hold.ShapePoints == null)
        {
            TakeSnapshot();
            hold.ShapePoints = ShapePoint.DefaultOctagon(hold.Radius);
            _updatedHoldIds.Add(hold.Id);
        }
    }
}
