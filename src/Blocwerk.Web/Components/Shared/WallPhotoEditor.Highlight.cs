// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.HoldMoves;
using Blocwerk.Shared.Ui.Overlay;
using Blocwerk.Web.Components.Shared.HoldTools;
using Blocwerk.Web.Components.Shared.Toolbar;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Blocwerk.Web.Components.Shared;

/// <summary>The new face's highlight "Changes" and its layers.</summary>
public partial class WallPhotoEditor
{
    private bool layersOpen;
    private bool layerPull;
    private bool layerNotFound;

    /// <summary>Whether the holds the last update did not find are drawn like the others: the page's switch, or the layer.</summary>
    private bool DrawsKept => ShowKeptHolds || (HasNewFace && layerNotFound);

    private int KeptCount => Holds.Count(h => h.KeptUnconfirmedGeneration is not null);

    private ToolbarItem LayersItem => new()
    {
        Id = "layers", Kind = ToolbarItemKind.Toggle, Label = "Layers and highlights", Icon = IconLayers,
        Visible = () => HasNewFace, IsOn = () => layersOpen,
        Badge = () => ChangeReview && Holds.Count(h => KindOf(h) is not null) is > 0 and var n ? BrowserSize.N(n) : null,
        OnInvoke = EventCallback.Factory.Create(this, () => layersOpen = !layersOpen),
    };

    /// <summary>
    /// What a highlight can leave bright, only on a panel: elsewhere there is no update to look back on. Every kind is in
    /// it, also with no hold.
    /// </summary>
    private IReadOnlyDictionary<HoldChangeKind, IReadOnlyList<Guid>> HighlightKinds
    {
        get
        {
            var kinds = Enum.GetValues<HoldChangeKind>().ToDictionary(k => k, _ => new List<Guid>());
            foreach (var hold in ChangeReview ? Holds : [])
            {
                if (KindOf(hold) is { } kind)
                {
                    kinds[kind].Add(hold.Id);
                }
            }

            return kinds.ToDictionary(k => k.Key, k => (IReadOnlyList<Guid>)k.Value);
        }
    }

    /// <summary>The moved holds' lines; what the other kinds say, the browser knows.</summary>
    private Dictionary<Guid, string> HighlightNotes => Holds
        .Where(h => KindOf(h) == HoldChangeKind.Moved)
        .ToDictionary(h => h.Id, h => HoldChanges.Describe(HoldChangeKind.Moved, HoldMoves.GetValueOrDefault(h.Id)));

    /// <summary>
    /// The holds the last update did not find, while no layer shows them: they are on the page, and css draws them only
    /// under a highlight that names them, so that highlight needs nothing from here.
    /// </summary>
    private RenderFragment? NotFoundHolds => !HasNewFace || !ChangeReview || DrawsKept || KeptCount == 0 ? null : builder =>
    {
        builder.OpenElement(0, "g");
        builder.AddAttribute(1, "class", "wall-lost");
        foreach (var hold in Holds.Where(h => h.KeptUnconfirmedGeneration is not null))
        {
            builder.OpenComponent<HoldShape>(2);
            builder.SetKey(hold.Id);
            builder.AddComponentParameter(3, nameof(HoldShape.HoldId), hold.Id);
            builder.AddComponentParameter(4, nameof(HoldShape.X), hold.X);
            builder.AddComponentParameter(5, nameof(HoldShape.Y), hold.Y);
            builder.AddComponentParameter(6, nameof(HoldShape.Radius), hold.Radius);
            builder.AddComponentParameter(7, nameof(HoldShape.ShapePoints), hold.ShapePoints.AsDocumentRing());
            builder.AddComponentParameter(8, nameof(HoldShape.ShapeHoles), hold.ShapeHoles.AsDocumentRings());
            builder.AddComponentParameter(9, nameof(HoldShape.Foot), hold.Category == HoldCategory.Foot);
            builder.AddComponentParameter(10, nameof(HoldShape.Fill), "transparent");
            builder.AddComponentParameter(11, nameof(HoldShape.Stroke), _selectedHoldId == hold.Id ? "#ffffff" : GetHoldStrokeColor(hold));
            builder.AddComponentParameter(12, nameof(HoldShape.StrokeWidth), "0.25");
            builder.AddComponentParameter(13, nameof(HoldShape.Kept), true);
            builder.AddComponentParameter(14, nameof(HoldShape.Style), "cursor: pointer");
            builder.AddComponentParameter(15, nameof(HoldShape.OnClick), HoldClickCallback(hold.Id));
            builder.AddComponentParameter(16, nameof(HoldShape.OnPointerDown), HoldDownCallback(hold.Id));
            builder.CloseComponent();
        }

        builder.CloseElement();
    };

    /// <summary>The pull directions without the Pull tool, which draws its own.</summary>
    private RenderFragment? PullLayer => !HasNewFace || !layerPull || _mode == HoldTouchupTool.Pull ? null : builder =>
    {
        builder.OpenComponent<HoldPullMarks>(0);
        builder.AddComponentParameter(1, nameof(HoldPullMarks.Marks), PullMarks());
        builder.AddComponentParameter(2, nameof(HoldPullMarks.Scale), HandleScale);
        builder.AddComponentParameter(3, nameof(HoldPullMarks.DotClick), (Func<Guid, EventCallback<MouseEventArgs>>)HoldClickCallback);
        builder.AddComponentParameter(4, nameof(HoldPullMarks.BrowserSized), true);
        builder.CloseComponent();
    };

    private HoldChangeKind? KindOf(Hold hold) => HoldChanges.KindOf(hold, IsNewThisGeneration(hold), HoldMoves.GetValueOrDefault(hold.Id));

    /// <summary>A step of the walk selects the hold, so its options offer what can be done about it.</summary>
    private void SelectOnWalk(Guid holdId)
    {
        if (!CanEdit || CurrentHold(holdId) is not { } hold)
        {
            return;
        }

        if (_mode != HoldTouchupTool.Move)
        {
            SetMode(HoldTouchupTool.Move);
        }

        pendingDeleteHoldId = null;
        CancelStackPick();
        (_selectedHoldId, _selectedRadius) = (hold.Id, hold.Radius);
    }
}
