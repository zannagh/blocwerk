// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Blocwerk.Web.Components.Shared;

/// <summary>The Shape tool's points, and opening the editor on one hold's outline.</summary>
public partial class WallPhotoEditor
{
    private void ApplyInitialShapeEdit()
    {
        if (InitialShapeEditHoldId is not { } id || _appliedInitialShapeEdit == id
            || Holds.FirstOrDefault(h => h.Id == id) is not { } hold)
        {
            return;
        }

        _appliedInitialShapeEdit = id;

        // Not SetMode: that also stores the tool as the member's editor preference, and a one-off
        // adjustment must not make the main wall editor reopen in the shape tool.
        tools.SetTool(HoldTouchupTool.Shape);
        ClearToolState(HoldTouchupTool.Shape);
        ShapeEditHoldId = id;
        if (hold.ShapePoints is not { Count: >= 3 })
        {
            hold.ShapePoints = ShapePoint.DefaultOctagon(hold.Radius);
            handChoices.Note(hold, nameof(Hold.ShapePoints));      // to be saved also when it is taken as is
        }

        EnsureSnapshot();      // after the outline above: Discard goes back to it

        // Counted as an edit from the start, so Save hands a new outline back even if it is taken as is.
        _updatedHoldIds.Add(id);
        EndHistory();      // the history starts from here
        _pendingShapeFocus = true;
    }

    private async Task FocusInitialShapeHoldAsync()
    {
        if (!_pendingShapeFocus || Holds.FirstOrDefault(h => h.Id == InitialShapeEditHoldId) is not { } hold)
        {
            return;
        }

        _pendingShapeFocus = false;
        var zoom = Math.Clamp(0.12 / Math.Max(hold.Radius, 0.004), 2.0, 10.0);
        await JS.InvokeVoidAsync("bwViewport.centerOn", _viewportRef, hold.X, hold.Y, zoom);
    }

    private void OnShapePointSizeChange(ChangeEventArgs e)
    {
        if (int.TryParse(e.Value?.ToString(), out var val))
            _shapePointRadius = val / 10.0;
    }

    private void AddShapePoint()
    {
        var h = Holds.FirstOrDefault(x => x.Id == ShapeEditHoldId);
        if (h is null || ShapeEditPoints(h) is not { Count: >= 3 }) return;
        TakeSnapshot();
        h.ShapePoints = DrawnOutline(h);      // a round hold gets the offered outline with this edit
        var pts = ShapeEditPoints(h)!;
        // Split the longest edge so the polygon gains detail where it's coarsest.
        var edgeIdx = 0;
        var longest = -1.0;
        for (var i = 0; i < pts.Count; i++)
        {
            var a = pts[i];
            var b = pts[(i + 1) % pts.Count];
            var lenSq = (b.Dx - a.Dx) * (b.Dx - a.Dx) + (b.Dy - a.Dy) * (b.Dy - a.Dy);
            if (lenSq > longest) { longest = lenSq; edgeIdx = i; }
        }

        var p1 = pts[edgeIdx];
        var p2 = pts[(edgeIdx + 1) % pts.Count];
        pts.Insert(edgeIdx + 1, new ShapePoint { Dx = (p1.Dx + p2.Dx) / 2, Dy = (p1.Dy + p2.Dy) / 2 });
        AfterShapeEdit(h, pts);
        DropPocketHoles(h);
        _updatedHoldIds.Add(h.Id);
    }

    private void RemoveShapePoint()
    {
        var h = Holds.FirstOrDefault(x => x.Id == ShapeEditHoldId);
        if (h is null || ShapeEditPoints(h) is not { Count: > 3 }) return;
        TakeSnapshot();
        h.ShapePoints = DrawnOutline(h);      // a round hold gets the offered outline with this edit
        var pts = ShapeEditPoints(h)!;
        pts.RemoveAt(pts.Count - 1);
        AfterShapeEdit(h, pts);
        DropPocketHoles(h);
        _updatedHoldIds.Add(h.Id);
    }
}
