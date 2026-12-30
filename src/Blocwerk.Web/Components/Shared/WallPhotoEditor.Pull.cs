// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Documents;
using Blocwerk.Shared.Ui.Overlay;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Web.Components.Shared.HoldTools;
using Blocwerk.Web.Components.Shared.Toolbar;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.JSInterop;

namespace Blocwerk.Web.Components.Shared;

/// <summary>
/// The pull-direction tool: press on a hold's centre dot and drag toward where a climber pulls it, or tap a hold and then
/// tap where it is pulled toward (or pick a straight direction). The direction is a pending edit of the working copy,
/// saved with the batch like every other change and undone with it.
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
        ShortcutKey = "W", Icon = b => b.AddMarkupContent(0, PullIconMarkup), Visible = () => HoldToolsAvailable && HasPull, Row = RowPull,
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
        builder.AddComponentParameter(12, nameof(HoldPullRow.OnDone), EventCallback.Factory.Create(this, () => (pullHoldId, squeezeHint) = (null, null)));
        builder.CloseComponent();
        builder.AddContent(13, PullSuggestionRow);
        builder.CloseElement();
    };

    /// <summary>
    /// While the tool is on: a notch on every hold with a direction, the thin arrow of the chosen hold (and of a hovered
    /// one), the centre dots a direction is dragged from, every squeeze axis, and a ring around the chosen hold.
    /// </summary>
    private RenderFragment PullOverlay => builder =>
    {
        if (!CanEdit || _mode != HoldTouchupTool.Pull)
        {
            return;
        }

        builder.OpenComponent<HoldPullMarks>(0);
        builder.AddComponentParameter(1, nameof(HoldPullMarks.Marks), PullMarks());
        builder.AddComponentParameter(2, nameof(HoldPullMarks.ChosenId), pullHoldId);
        builder.AddComponentParameter(3, nameof(HoldPullMarks.Scale), HandleScale);
        builder.AddComponentParameter(4, nameof(HoldPullMarks.Dots), !squeezeMode);
        builder.AddComponentParameter(5, nameof(HoldPullMarks.DotClick), (Func<Guid, EventCallback<MouseEventArgs>>)HoldClickCallback);
        builder.AddComponentParameter(6, nameof(HoldPullMarks.BrowserSized), HasNewFace);
        builder.CloseComponent();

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
            builder.OpenElement(18, "circle");
            builder.AddAttribute(19, "cx", F(aimed.X * 100));
            builder.AddAttribute(20, "cy", F(aimed.Y * 100));
            builder.AddAttribute(21, "r", F((aimed.Radius * 100) + 0.8));
            builder.AddAttribute(22, "fill", "none");
            builder.AddAttribute(23, "stroke", "#ffd700");
            builder.AddAttribute(24, "stroke-width", HandleStroke(0.3));
            builder.AddAttribute(25, "style", "pointer-events: none");
            builder.CloseElement();
        }
    };

    /// <summary>The holds on the overlay as the Pull tool's marks see them: the ones drawn, at their drawn size.</summary>
    private List<HoldPullMark> PullMarks() =>
    [
        .. Holds.Where(h => h.KeptUnconfirmedGeneration is null || DrawsKept).Select(h =>
        {
            var foot = h.Category == HoldCategory.Foot;
            var shape = h.ShapePoints.AsDocumentRing();
            return new HoldPullMark(
                h.Id, h.X, h.Y, foot ? h.Radius * HoldShape.CompactFoot : h.Radius, foot && shape is null, shape,
                DocumentPoint.Of(h.PullDx, h.PullDy));
        }),
    ];

    /// <summary>
    /// A tap in the Pull tool, on a hold (<paramref name="tapped"/>) or on the bare photo (null). While a hold is chosen
    /// the tap aims it, wherever it lands; otherwise a tap on a hold chooses it (<see cref="PullTapRouting"/>).
    /// </summary>
    private async Task OnPullTapAsync(Hold? tapped, MouseEventArgs e)
    {
        switch (PullTapRouting.Route(PullHold?.Id, tapped?.Id, squeezeMode))
        {
            case PullTap.Choose:
                pullHoldId = tapped!.Id;

                // As in every other tool, the tap that picks a hold also reveals its name.
                _revealNameHoldId = _revealNameHoldId == tapped.Id ? null : tapped.Id;
                break;
            case PullTap.Aim:
                await AimPullAsync(e);
                break;
        }
    }

    /// <summary>A tap on the photo aims the chosen hold at it: the arrow runs from the hold toward the tap.</summary>
    private async Task AimPullAsync(MouseEventArgs e)
    {
        if (squeezeMode || PullHold is not { } hold)
        {
            return;
        }

        var pos = await JS.InvokeAsync<RelativePos>("wallEditor.getRelativePosition", _containerRef, e.ClientX, e.ClientY);
        if (PullTapRouting.AimAt(hold.X, hold.Y, hold.Radius, pos.X, pos.Y) is { } aim)
        {
            WritePull(hold, aim.Dx, aim.Dy);
        }
    }

    /// <summary>
    /// The end of a drag from a hold's centre dot, which ran in the browser (wall-pull-drag.js): points that hold from its
    /// centre toward where the pointer was let go. A drag is a gesture of its own and leaves the chosen hold as it was, so
    /// the next tap on another hold chooses that hold rather than re-aiming the dragged one.
    /// </summary>
    /// <param name="holdId">The hold, as rendered in <c>data-pull-dot</c>.</param>
    /// <param name="dx">From the centre to the release point, across the photo (0..1).</param>
    /// <param name="dy">The same, down the photo.</param>
    /// <returns>False when nothing was written.</returns>
    [JSInvokable]
    public async Task<bool> CommitPullDrag(string holdId, double dx, double dy)
    {
        if (!CanEdit || _mode != HoldTouchupTool.Pull || squeezeMode || !Guid.TryParse(holdId, out var id)
            || CurrentHold(id) is not { } hold || !double.IsFinite(dx) || !double.IsFinite(dy))
        {
            return false;
        }

        var written = WritePull(hold, dx, dy);
        await InvokeAsync(StateHasChanged);
        return written;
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

    private bool WritePull(Hold hold, double dx, double dy)
    {
        var length = Math.Sqrt((dx * dx) + (dy * dy));
        if (!(length > 1e-6))
        {
            return false;
        }

        TakeSnapshot();
        hold.SetPull(PullArrowOf(hold, dx, dy));
        _updatedHoldIds.Add(hold.Id);
        return true;
    }

    private static ShapePoint PullArrowOf(Hold hold, double dx, double dy)
    {
        var (length, radius) = (Math.Sqrt((dx * dx) + (dy * dy)), Math.Max(hold.Radius, 0.005));
        var scale = Math.Clamp(length, radius * PullMinRadii, radius * PullMaxRadii) / length;
        return new ShapePoint { Dx = dx * scale, Dy = dy * scale };
    }
}
