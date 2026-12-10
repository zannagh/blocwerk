// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Documents;
using Blocwerk.Shared.Ui.Overlay;
using Blocwerk.Core.Entities;
using Blocwerk.Web.Components.Shared.HoldTools;
using Blocwerk.Web.Components.Shared.Toolbar;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace Blocwerk.Web.Components.Shared;

/// <summary>
/// The pull-direction tool: tap a hold, then tap where a climber pulls it toward (or pick a straight direction). The
/// arrow is a pending edit of the working copy, saved with the batch like every other change and undone with it.
/// </summary>
public partial class WallPhotoEditor
{
    private const string PullIconMarkup = "<svg viewBox=\"0 0 24 24\" fill=\"none\" stroke=\"currentColor\" stroke-width=\"2\" width=\"20\" height=\"20\"><circle cx=\"12\" cy=\"7\" r=\"4\" /><path d=\"M12 11v10M8 17l4 4 4-4\" /></svg>";

    // The drawn arrow's length, in hold radii: long enough to read, short of the neighbouring holds. Only the direction is meant.
    private const double PullMinRadii = 1.2;
    private const double PullMaxRadii = 3.5;

    private Guid? pullHoldId;

    // The Pull tool's second mode: a pinch's squeeze axis, dragged across the hold from thumb side to finger side.
    private bool squeezeMode;

    // The press of a squeeze drag, stored at pointer-down before anything awaits (a quick tap's release may arrive while a
    // round-trip is still out), in screen coordinates; both ends are turned into photo coordinates at release. Any new
    // press replaces it, and a cancelled drag drops it.
    private (double ClientX, double ClientY, Guid? HoldId)? squeezePress;
    private string? squeezeHint;

    private ToolbarItem PullItem => new()
    {
        Id = "pull", Kind = ToolbarItemKind.Tool, Tool = HoldTouchupTool.Pull, Label = "Pull direction",
        ShortcutKey = "W", Icon = b => b.AddMarkupContent(0, PullIconMarkup), Visible = () => WallHoldToolsAvailable, Row = RowPull,
    };

    private Hold? PullHold => pullHoldId is { } id ? Holds.FirstOrDefault(h => h.Id == id) : null;

    private RenderFragment RowPull => builder =>
    {
        var hold = PullHold;
        builder.OpenElement(0, "div");
        builder.AddAttribute(1, "class", "option-bar");
        builder.OpenComponent<HoldPullRow>(2);
        builder.AddComponentParameter(3, nameof(HoldPullRow.HoldLabel), hold is null ? null : StackLabel(hold));
        builder.AddComponentParameter(4, nameof(HoldPullRow.HasPull), hold?.PullDx is not null);
        builder.AddComponentParameter(5, nameof(HoldPullRow.OnDirection), EventCallback.Factory.Create<(double Dx, double Dy)>(this, SetPullDirection));
        builder.AddComponentParameter(6, nameof(HoldPullRow.OnClear), EventCallback.Factory.Create(this, ClearPull));
        builder.AddComponentParameter(7, nameof(HoldPullRow.Squeeze), squeezeMode);
        builder.AddComponentParameter(8, nameof(HoldPullRow.HasSqueeze), hold?.SqueezeDx is not null);
        builder.AddComponentParameter(9, nameof(HoldPullRow.OnSqueezeMode), EventCallback.Factory.Create<bool>(this, on => (squeezeMode, squeezePress, squeezeHint) = (on, null, null)));
        builder.AddComponentParameter(11, nameof(HoldPullRow.SqueezeHint), squeezeHint);
        builder.AddComponentParameter(10, nameof(HoldPullRow.OnClearSqueeze), EventCallback.Factory.Create(this, ClearSqueeze));
        builder.CloseComponent();
        builder.CloseElement();
    };

    /// <summary>While the tool is on: every hold's arrow, and a ring around the hold being aimed.</summary>
    private RenderFragment PullOverlay => builder =>
    {
        if (!CanEdit || _mode != HoldTouchupTool.Pull)
        {
            return;
        }

        foreach (var hold in Holds.Where(h => h.PullDx is not null))
        {
            builder.OpenComponent<HoldPullArrow>(0);
            builder.AddComponentParameter(1, nameof(HoldPullArrow.X), hold.X);
            builder.AddComponentParameter(2, nameof(HoldPullArrow.Y), hold.Y);
            builder.AddComponentParameter(3, nameof(HoldPullArrow.Radius), hold.Radius);
            builder.AddComponentParameter(4, nameof(HoldPullArrow.Pull), DocumentPoint.Of(hold.PullDx, hold.PullDy));
            builder.SetKey(hold.Id);
            builder.CloseComponent();
        }

        foreach (var hold in Holds.Where(h => h.SqueezeDx is not null))
        {
            builder.OpenComponent<HoldSqueezeMark>(13);
            builder.AddComponentParameter(14, nameof(HoldSqueezeMark.X), hold.X);
            builder.AddComponentParameter(15, nameof(HoldSqueezeMark.Y), hold.Y);
            builder.AddComponentParameter(16, nameof(HoldSqueezeMark.Radius), hold.Radius);
            builder.AddComponentParameter(17, nameof(HoldSqueezeMark.Squeeze), DocumentPoint.Of(hold.SqueezeDx, hold.SqueezeDy));
            builder.SetKey(hold.Id);
            builder.CloseComponent();
        }

        if (PullHold is { } aimed)
        {
            builder.OpenElement(5, "circle");
            builder.AddAttribute(6, "cx", F(aimed.X * 100));
            builder.AddAttribute(7, "cy", F(aimed.Y * 100));
            builder.AddAttribute(8, "r", F((aimed.Radius * 100) + 0.8));
            builder.AddAttribute(9, "fill", "none");
            builder.AddAttribute(10, "stroke", "#ffd700");
            builder.AddAttribute(11, "stroke-width", F(0.3 * HandleScale));
            builder.AddAttribute(12, "style", "pointer-events: none");
            builder.CloseElement();
        }
    };

    /// <summary>A tap on the photo aims the chosen hold at it: the arrow runs from the hold toward the tap.</summary>
    private async Task AimPullAsync(MouseEventArgs e)
    {
        if (squeezeMode || PullHold is not { } hold)
        {
            return;
        }

        var pos = await JS.InvokeAsync<RelativePos>("wallEditor.getRelativePosition", _containerRef, e.ClientX, e.ClientY);
        WritePull(hold, pos.X - hold.X, pos.Y - hold.Y);
    }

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
        var length = Math.Sqrt((dx * dx) + (dy * dy));
        if (length < Math.Max(hold.Radius * 0.5, 0.004))
        {
            return;
        }

        var scale = Math.Max(hold.Radius, 0.005) * 2 / length;
        TakeSnapshot();
        hold.SetSqueeze(new ShapePoint { Dx = dx * scale, Dy = dy * scale });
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

    private void SetPullDirection((double Dx, double Dy) direction)
    {
        if (PullHold is { } hold)
        {
            WritePull(hold, direction.Dx, direction.Dy);
        }
    }

    private void ClearPull()
    {
        if (PullHold is not { } hold || hold.PullDx is null)
        {
            return;
        }

        TakeSnapshot();
        hold.SetPull(null);
        _updatedHoldIds.Add(hold.Id);
    }

    private void WritePull(Hold hold, double dx, double dy)
    {
        var length = Math.Sqrt((dx * dx) + (dy * dy));
        if (!(length > 1e-6))
        {
            return;
        }

        var radius = Math.Max(hold.Radius, 0.005);
        var scale = Math.Clamp(length, radius * PullMinRadii, radius * PullMaxRadii) / length;
        TakeSnapshot();
        hold.SetPull(new ShapePoint { Dx = dx * scale, Dy = dy * scale });
        _updatedHoldIds.Add(hold.Id);
    }
}
