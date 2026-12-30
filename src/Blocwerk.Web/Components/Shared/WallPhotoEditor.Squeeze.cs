// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Web.Components.Shared.HoldTools;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace Blocwerk.Web.Components.Shared;

/// <summary>The Pull tool's Squeeze mode: a pinch's axis, dragged across the hold, and its end.</summary>
public partial class WallPhotoEditor
{
    /// <summary>A press on a hold in Squeeze mode starts the drag across it (thumb side first).</summary>
    private void PressSqueeze(Hold hold, PointerEventArgs e) => (squeezePress, squeezeHint) = ((e.ClientX, e.ClientY, hold.Id), null);

    /// <summary>A press off every hold: in Squeeze mode it may start a drag beside a hold (SqueezeStartPick at release).</summary>
    private void OnSvgPointerDown(PointerEventArgs e)
    {
        squeezePress = CanEdit && _mode == HoldTouchupTool.Pull && squeezeMode ? (e.ClientX, e.ClientY, null) : null;
    }

    /// <summary>A cancelled pointer (the browser took the gesture, e.g. to scroll) never saves an axis.</summary>
    private Task OnSvgPointerCancel(PointerEventArgs e)
    {
        if (squeezePress is not null)
        {
            squeezePress = null;
            return Task.CompletedTask;
        }

        return OnSvgMouseUp(e);
    }

    /// <summary>
    /// The release ends the drag: from the press to here is the axis. A press beside a hold counts for the nearest one in
    /// reach; a tap (no drag) only chooses the hold.
    /// </summary>
    private async Task FinishSqueezeAsync(MouseEventArgs e)
    {
        if (squeezePress is not { } press)
        {
            return;
        }

        squeezePress = null;
        var from = await JS.InvokeAsync<RelativePos>("wallEditor.getRelativePosition", _containerRef, press.ClientX, press.ClientY);
        var to = await JS.InvokeAsync<RelativePos>("wallEditor.getRelativePosition", _containerRef, e.ClientX, e.ClientY);
        var hold = press.HoldId is { } id ? CurrentHold(id) : SqueezeStartPick.Nearest(Holds, from.X, from.Y);
        if (hold is null)
        {
            squeezeHint = "Start the drag on the pinch, on the thumb side.";
            return;
        }

        pullHoldId = hold.Id;
        squeezeHint = null;
        var (dx, dy) = (to.X - from.X, to.Y - from.Y);
        if (Math.Sqrt((dx * dx) + (dy * dy)) >= Math.Max(hold.Radius * 0.5, 0.004))
        {
            WriteSqueeze(hold, dx, dy);
        }
    }

    private void WriteSqueeze(Hold hold, double dx, double dy)
    {
        var scale = Math.Max(hold.Radius, 0.005) * 2 / Math.Sqrt((dx * dx) + (dy * dy));
        TakeSnapshot();
        hold.SetSqueeze(new ShapePoint { Dx = dx * scale, Dy = dy * scale });
        handChoices.Note(hold, nameof(Hold.SqueezeDx), nameof(Hold.SqueezeDy));
        _updatedHoldIds.Add(hold.Id);
    }

    private void ClearSqueeze()
    {
        if (PullHold is not { } hold || hold.SqueezeDx is null)
        {
            return;
        }

        TakeSnapshot();
        hold.SetSqueeze(null);
        _updatedHoldIds.Add(hold.Id);
    }
}
