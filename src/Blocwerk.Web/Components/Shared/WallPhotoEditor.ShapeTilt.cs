// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace Blocwerk.Web.Components.Shared;

/// <summary>The tool that tilts the outline of one hold.</summary>
public partial class WallPhotoEditor
{
    // ---- per-hold ShapeTilt -----------------------------------------------
    private Guid? _shapeTiltHoldId;
    private List<ShapePoint>? _shapeTiltSnapshot;
    private List<List<ShapePoint>>? _shapeTiltHolesSnapshot;
    private double _shapeTiltAngleX, _shapeTiltAngleY;
    private double _shapeTiltDragStartX, _shapeTiltDragStartY;
    private bool _shapeTiltDragging;
    private bool shapeTiltStartedRound;
    private const double ShapeTiltGain = 16.0;
    private const double ShapeTiltPerspective = 0.8;

    private void BeginShapeTilt(Hold hold)
    {
        _shapeTiltHoldId = hold.Id;
        CaptureShapeTiltSnapshot(hold);
        _shapeTiltAngleX = 0;
        _shapeTiltAngleY = 0;
    }

    private void CaptureShapeTiltSnapshot(Hold hold)
    {
        shapeTiltStartedRound = hold.ShapePoints == null;
        _shapeTiltSnapshot = (hold.ShapePoints ?? ShapePoint.DefaultOctagon(hold.Radius))
            .Select(sp => new ShapePoint { Dx = sp.Dx, Dy = sp.Dy }).ToList();
        _shapeTiltHolesSnapshot = ShapePoint.CloneRings(hold.ShapeHoles);
    }

    private void ClearShapeTiltSnapshot()
    {
        _shapeTiltSnapshot = null;
        _shapeTiltHolesSnapshot = null;
    }

    private async Task StartShapeTiltDrag(MouseEventArgs e, Hold hold)
    {
        if (!CanEdit || _mode != HoldTouchupTool.ShapeTilt) return;
        if (_shapeTiltSnapshot == null) CaptureShapeTiltSnapshot(hold);
        var pos = await JS.InvokeAsync<RelativePos>("wallEditor.getRelativePosition", _containerRef, e.ClientX, e.ClientY);
        TakeSnapshot();      // before the drag counts as active, which keeps the step open
        _shapeTiltDragging = true;
        _shapeTiltDragStartX = pos.X;
        _shapeTiltDragStartY = pos.Y;
    }

    private void ApplyShapeTilt()
    {
        var hold = Holds.FirstOrDefault(h => h.Id == _shapeTiltHoldId);
        if (hold == null || _shapeTiltSnapshot == null) return;
        EnsureSnapshot();      // new holds handed in during the drag have dropped it
        hold.ShapePoints ??= ShapePoint.DefaultOctagon(hold.Radius);      // a round hold's first tilt
        var cax = Math.Cos(_shapeTiltAngleX); var sax = Math.Sin(_shapeTiltAngleX);
        var cay = Math.Cos(_shapeTiltAngleY); var say = Math.Sin(_shapeTiltAngleY);
        var count = Math.Min(_shapeTiltSnapshot.Count, hold.ShapePoints.Count);
        for (var i = 0; i < count; i++)
        {
            var sp = _shapeTiltSnapshot[i];
            var dx = sp.Dx;
            var dy = sp.Dy;
            var dz = 0.0;
            var y1 = dy * cax - dz * sax;
            var z1 = dy * sax + dz * cax;
            var x2 = dx * cay + z1 * say;
            var z2 = -dx * say + z1 * cay;
            var scale = 1.0 / (1.0 + z2 * ShapeTiltPerspective);
            hold.ShapePoints[i].Dx = x2 * scale;
            hold.ShapePoints[i].Dy = y1 * scale;
        }
        DropPocketHoles(hold);
        _updatedHoldIds.Add(hold.Id);
    }

    private void ResetShapeTilt()
    {
        var hold = Holds.FirstOrDefault(h => h.Id == _shapeTiltHoldId);
        if (hold == null || _shapeTiltSnapshot == null || hold.ShapePoints == null) return;
        TakeSnapshot();
        for (var i = 0; i < _shapeTiltSnapshot.Count && i < hold.ShapePoints.Count; i++)
        {
            hold.ShapePoints[i].Dx = _shapeTiltSnapshot[i].Dx;
            hold.ShapePoints[i].Dy = _shapeTiltSnapshot[i].Dy;
        }

        // The outline is back to the snapshot, so the pocket holes measured against it come back too.
        hold.ShapeHoles = ShapePoint.CloneRings(_shapeTiltHolesSnapshot);
        if (shapeTiltStartedRound)
        {
            hold.ShapePoints = null;
            circleResetIds.Add(hold.Id);      // said outright, for a tilt that was saved meanwhile
        }

        _shapeTiltAngleX = _shapeTiltAngleY = 0;
        _updatedHoldIds.Add(hold.Id);
        StateHasChanged();
    }
}
