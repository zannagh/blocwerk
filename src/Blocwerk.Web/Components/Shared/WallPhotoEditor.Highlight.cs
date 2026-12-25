// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.HoldMoves;
using Blocwerk.Core.Holds;
using Blocwerk.Web.Components.Shared.HoldTools;
using Blocwerk.Web.Components.Shared.Toolbar;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;

namespace Blocwerk.Web.Components.Shared;

/// <summary>The new face's highlights and its layers.</summary>
public partial class WallPhotoEditor
{
    private bool layersOpen;
    private bool layerPull;
    private bool layerNotFound;

    /// <summary>Whether the holds the last update did not find are drawn like the others: the page's switch, or the layer.</summary>
    private bool DrawsKept => ShowKeptHolds || (HasNewFace && layerNotFound);

    /// <summary>
    /// Whether the holds the last update did not find are on the page while <see cref="DrawsKept"/> is off: css shows them
    /// only under a highlight that names them, so that highlight needs nothing from here.
    /// </summary>
    private bool HighlightsKept => HasNewFace && ChangeReview;

    private int KeptCount => Holds.Count(h => h.KeptUnconfirmedGeneration is not null);

    private ToolbarItem LayersItem => new()
    {
        Id = "layers", Kind = ToolbarItemKind.Toggle, Label = "Layers and highlights", Icon = IconLayers,
        Visible = () => HasHighlights, IsOn = () => layersOpen,
        Badge = () => ChangeReview && Holds.Count(h => KindOf(h) is not null) is > 0 and var n ? BrowserSize.N(n) : null,
        OnInvoke = EventCallback.Factory.Create(this, ToggleLayers),
    };

    /// <summary>The highlight that is on, if it is one whose holds are sent only then.</summary>
    private string? chosenHighlight;

    private WallHighlightBar? highlightBar;

    /// <summary>The holds a highlight can name: one the update did not find is on the photo only while its layer is on.</summary>
    private List<Hold> HoldsOnPhoto => [.. Holds.Where(h => h.KeptUnconfirmedGeneration is null || DrawsKept)];

    /// <summary>
    /// What can be highlighted. The changes only on a panel: elsewhere there is no update to look back on. A chip is in it
    /// also with no hold.
    /// </summary>
    private IReadOnlyList<WallHighlight> Highlights =>
    [
        .. MoreHighlights,
        .. ChangeReview ? [WallChangesHighlight.Of(Holds.ToLookup(KindOf, h => h.Id))] : Array.Empty<WallHighlight>(),
        .. UsageOffered ? [UsageHighlight] : Array.Empty<WallHighlight>(),
        WallDetailsHighlights.Missing(HoldsOnPhoto, chosenHighlight == WallDetailsHighlights.MissingKey),
        WallDetailsHighlights.Suggested(HoldsOnPhoto, chosenHighlight == WallDetailsHighlights.SuggestedKey),
    ];

    /// <summary>The lines about single holds, a moved or a suggested one; the other chips say the same of each of their holds.</summary>
    private Dictionary<Guid, string> HighlightNotes => chosenHighlight == WallDetailsHighlights.SuggestedKey
        ? Holds.Where(SuggestedColorBadge.Shows).ToDictionary(h => h.Id, h => $"Suggested: {ColorName(h)}")
        : Holds
            .Where(h => KindOf(h) == HoldChangeKind.Moved)
            .ToDictionary(h => h.Id, h => HoldChanges.Describe(HoldChangeKind.Moved, HoldMoves.GetValueOrDefault(h.Id)));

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

    private static string ColorName(Hold hold) =>
        HoldPalette.ColorsFor(hold.Material).FirstOrDefault(c => c.Key == hold.Color)?.DisplayName ?? hold.Color ?? string.Empty;

    /// <summary>The browser has turned on a highlight that needs something from here, or turned one off.</summary>
    private Task OnHighlightChosenAsync(string? key)
    {
        chosenHighlight = key;
        return ShownUsageForHighlightAsync();
    }

    /// <summary>A key turns a highlight on, and off again.</summary>
    private Task ToggleHighlightAsync(string key) => highlightBar?.ToggleAsync(key) ?? Task.CompletedTask;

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
