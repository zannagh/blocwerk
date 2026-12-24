// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.HoldMoves;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Shared;

/// <summary>What a page hands to the wall editor, and the callbacks it gets back.</summary>
public partial class WallPhotoEditor
{
    [Parameter] public Guid WallId { get; set; }
    [Parameter] public List<Hold> Holds { get; set; } = [];

    /// <summary>
    /// Also draw the holds the last update did not find again and nobody confirmed (faded, dashed). Off by default:
    /// they are asked about in the wall look-over. An admin switches it on to see or edit them here; any edit confirms.
    /// </summary>
    [Parameter] public bool ShowKeptHolds { get; set; }

    [Parameter] public List<ShapePoint> BorderPoints { get; set; } = [];
    [Parameter] public bool CanEdit { get; set; }

    /// <summary>
    /// Whether the wall-border tool is available. This is a wall-settings capability (admin/owner),
    /// separate from hold editing (<see cref="CanEdit"/>, which moderators also get). Defaults false
    /// so hold-only editors never expose the border tool.
    /// </summary>
    [Parameter] public bool CanEditShape { get; set; }

    /// <summary>
    /// Restricts the toolbar to the wall-border tool only (no hold-editing tools, redetect or clean).
    /// Used by the wall-shape settings card to edit the one per-wall border over the centre image
    /// without exposing per-panel hold editing. Requires <see cref="CanEditShape"/>; the canvas stays
    /// uncropped and opens straight in border mode.
    /// </summary>
    [Parameter] public bool BorderOnly { get; set; }
    [Parameter] public string? ShareToken { get; set; }

    /// <summary>
    /// When set, overrides the computed photo URL. Big walls point the editor at a specific
    /// panel's photo endpoint; single-image callers leave this null and keep the computed URL.
    /// </summary>
    [Parameter] public string? PhotoUrlOverride { get; set; }

    /// <summary>Set for a guest of a public wall, who is offered no editing: the idle hint then names no tools.</summary>
    [CascadingParameter] private Blocwerk.Core.Public.PublicGuestPage? Guest { get; set; }
    [Parameter] public EventCallback<Hold> OnHoldAdded { get; set; }
    [Parameter] public EventCallback<Hold> OnHoldUpdated { get; set; }
    [Parameter] public EventCallback<Guid> OnHoldDeleted { get; set; }
    [Parameter] public EventCallback OnRedetectRequested { get; set; }
    [Parameter] public EventCallback<List<ShapePoint>> OnBorderChanged { get; set; }
    [Parameter] public EventCallback<BatchChanges> OnBatchSave { get; set; }
    [Parameter] public EventCallback<Guid> OnMarkHoldModified { get; set; }

    /// <summary>
    /// Promotes a virtual hold to actual in place ("make actual" tool).
    /// Passes the virtual hold's id.
    /// </summary>
    [Parameter] public EventCallback<Guid> OnMakeHoldActual { get; set; }

    /// <summary>
    /// Merges a virtual hold into an existing detected hold ("make actual" tool).
    /// Passes the virtual hold id and the target actual hold id.
    /// </summary>
    [Parameter] public EventCallback<(Guid virtualHoldId, Guid actualHoldId)> OnMergeVirtualHold { get; set; }

    /// <summary>
    /// Merges two VIRTUAL holds that stand for the same physical hold ("join" tool). Passes the
    /// survivor (kept) hold id and the duplicate hold id that is absorbed into it.
    /// </summary>
    [Parameter] public EventCallback<(Guid survivorHoldId, Guid duplicateHoldId)> OnJoinVirtualHolds { get; set; }

    /// <summary>
    /// "This hold didn't physically change": restores boulders that went historic in a past update
    /// but whose holds all still exist. Passes the tapped hold's id. Works in any editor mode.
    /// </summary>
    [Parameter] public EventCallback<Guid> OnRestoreUnchangedHold { get; set; }

    /// <summary>
    /// Opens the standalone "link holds across panels" tool (see PanelLinkTool). The toolbar button is
    /// only shown when this has a delegate and <see cref="HasMultiplePanels"/> is set.
    /// </summary>
    [Parameter] public EventCallback OnLinkPanels { get; set; }

    /// <summary>True when the wall has two or more panels, so cross-panel hold linking is meaningful.</summary>
    [Parameter] public bool HasMultiplePanels { get; set; }

    [Parameter] public bool BottomToolbar { get; set; }

    // Enables the per-panel change-review overlay + "Marked changed" toggle in the live
    // editor: highlights holds flagged NeedsReview and lets the reviewer mark holds changed/unchanged.
    [Parameter] public bool ChangeReview { get; set; }

    // The ids of the loaded holds that CONTINUE an earlier hold — the panel's cross-generation lineage,
    // read server-side in one batched query (IWallPanelService.GetCarriedHoldsAsync) and handed down,
    // because nothing on a Hold entity records it. Empty by default so every call site that does not
    // supply it keeps its previous behaviour.
    [Parameter] public IReadOnlySet<Guid> CarriedHoldIds { get; set; } = new HashSet<Guid>();

    /// <summary>The moves the last update measured, by hold; from the same read. Only the new face shows them.</summary>
    [Parameter] public IReadOnlyDictionary<Guid, CarriedMove?> HoldMoves { get; set; } = new Dictionary<Guid, CarriedMove?>();

    /// <summary>
    /// Changes whenever the parent re-scopes this editor to a different subject (e.g. a big wall
    /// stepping between panels). A new token clears the per-panel edit tracking so unsaved holds
    /// never bleed onto the next panel. Null for single-subject callers (a no-op).
    /// </summary>
    [Parameter] public Guid? ResetToken { get; set; }

    /// <summary>
    /// Opens the editor straight in the shape tool on this hold, zoomed onto it — the wall update's shape
    /// review uses it to adjust one outline. A hold with no outline starts from the default octagon.
    /// Null (the default) changes nothing.
    /// </summary>
    [Parameter] public Guid? InitialShapeEditHoldId { get; set; }

    /// <summary>
    /// Supplies the hold-to-boulders map for the usage tool. The tool button is hidden
    /// when this is not wired up.
    /// </summary>
    [Parameter] public Func<Task<Dictionary<Guid, List<HoldUsageRef>>>>? OnRequestHoldUsage { get; set; }
}
