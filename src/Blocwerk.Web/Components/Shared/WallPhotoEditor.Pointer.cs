// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Holds;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace Blocwerk.Web.Components.Shared;

/// <summary>Taps and drags on the photo: adding a hold, the end of a hold's move, and the handles the server follows.</summary>
public partial class WallPhotoEditor
{
    private async Task OnSvgMouseDown(MouseEventArgs e)
    {
        if (!CanEdit) return;
        await Task.CompletedTask;
    }

    private void StartDrag(Hold hold)
    {
        if (!CanEdit || _mode != HoldTouchupTool.Move) return;
        _selectedHoldId = hold.Id;
        _selectedRadius = hold.Radius;
        TakeSnapshot();
    }

    /// <summary>
    /// The end of a hold drag, which ran entirely in the browser (wall-hold-drag.js): the one call a move
    /// makes. Moves the hold in the working copy by the dragged distance and marks it for the save, exactly
    /// as the per-pointer-move handler used to on release.
    /// </summary>
    /// <param name="holdId">The dragged hold's id as rendered in <c>data-hold</c>.</param>
    /// <param name="dx">Distance moved along X, in the photo's 0..1 space.</param>
    /// <param name="dy">Distance moved along Y.</param>
    /// <returns>False when the move was refused; the browser then puts the hold back.</returns>
    [JSInvokable]
    public bool CommitHoldMove(string holdId, double dx, double dy)
    {
        if (!CanEdit || _mode != HoldTouchupTool.Move || !Guid.TryParse(holdId, out var id))
        {
            return false;
        }

        var hold = Holds.FirstOrDefault(h => h.Id == id);
        if (hold == null)
        {
            return false;
        }

        // What sits on the hold moves with it and keeps its place on it.
        TakeSnapshot();
        var moved = HoldGeometryEdits.MoveWithStack(Holds, hold, dx, dy);
        if (moved.Count == 0)
        {
            return false;
        }

        _selectedHoldId = hold.Id;
        _selectedRadius = hold.Radius;
        moved.ForEach(TrackUpdate);
        StateHasChanged();
        return true;
    }

    // A handle drag the server follows move by move. Hold moves are not among them.
    private bool HandleDragActive => _shapeTiltDragging
        || _draggingBorderIdx.HasValue;

    private EventCallback<PointerEventArgs> handleDragMove;

    // Unset while no handle is dragged, which leaves the overlay without a pointermove listener at all.
    private EventCallback<PointerEventArgs> HandleDragMove => HandleDragActive
        ? (handleDragMove.HasDelegate ? handleDragMove : handleDragMove = EventCallback.Factory.Create<PointerEventArgs>(this, OnSvgMouseMove))
        : default;

    private void StartBorderDrag(int idx)
    {
        if (!CanEditShape)
        {
            return;
        }

        _draggingBorderIdx = idx;
    }

    private async Task OnSvgClick(MouseEventArgs e)
    {
        if (CloseMenuFromPhoto())
        {
            return;
        }

        if (CanEdit && _mode == HoldTouchupTool.Pull)
        {
            await OnPullTapAsync(null, e);
            return;
        }

        if (!CanEdit || _mode != HoldTouchupTool.Add) return;
        var pos = await JS.InvokeAsync<RelativePos>("wallEditor.getRelativePosition", _containerRef, e.ClientX, e.ClientY);
        var radius = _selectedRadius;
        TakeSnapshot();
        var hold = new Hold
        {
            Id = Guid.NewGuid(), WallId = WallId,
            X = Math.Clamp(pos.X, 0, 1), Y = Math.Clamp(pos.Y, 0, 1),
            Radius = radius, Category = _addCategory,
            Color = _addColor == "none" ? null : _addColor,
            Material = _addMaterial,
            IsOnKickboard = _addOnKickboard, IsAutoDetected = false,
        };
        _addedHolds.Add(hold);
        Holds.Add(hold);
    }

    private async Task OnSvgMouseMove(MouseEventArgs e)
    {
        // The listener is only attached during a handle drag (HandleDragMove); a move that was already
        // on its way when the drag ended finds nothing to do.
        if (!HandleDragActive)
        {
            return;
        }

        var pos = await JS.InvokeAsync<RelativePos>("wallEditor.getRelativePosition", _containerRef, e.ClientX, e.ClientY);

        if (_shapeTiltDragging && _shapeTiltSnapshot != null)
        {
            _shapeTiltAngleY = (pos.X - _shapeTiltDragStartX) * ShapeTiltGain;
            _shapeTiltAngleX = -(pos.Y - _shapeTiltDragStartY) * ShapeTiltGain;
            ApplyShapeTilt();
            StateHasChanged(); return;
        }

        if (_draggingBorderIdx.HasValue && _draggingBorderIdx.Value < BorderPoints.Count)
        {
            BorderPoints[_draggingBorderIdx.Value] = new ShapePoint { Dx = Math.Clamp(pos.X, 0, 1), Dy = Math.Clamp(pos.Y, 0, 1) };
            StateHasChanged();
        }
    }

    private async Task OnSvgMouseUp(EventArgs e)
    {
        if (squeezePress is not null && e is MouseEventArgs up) { await FinishSqueezeAsync(up); return; }
        if (_shapeTiltDragging) { _shapeTiltDragging = false; return; }
        if (_draggingBorderIdx.HasValue) { _draggingBorderIdx = null; await OnBorderChanged.InvokeAsync(BorderPoints); }
    }

    private record RelativePos(double X, double Y);
}
