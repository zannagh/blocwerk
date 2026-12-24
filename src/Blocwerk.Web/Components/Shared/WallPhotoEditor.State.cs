// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Blocwerk.Web.Components.Shared;

/// <summary>What the wall editor remembers between two renders.</summary>
public partial class WallPhotoEditor
{
    private Guid? _appliedInitialShapeEdit;
    private bool _pendingShapeFocus;

    /// <summary>
    /// True while this editor holds unsaved hold edits (adds/updates/deletes). Lets the parent
    /// warn before it re-scopes the editor (e.g. stepping panels) and drops them.
    /// </summary>
    public bool HasUnsavedChanges => _pendingChanges > 0;

    private Guid? _lastResetToken;

    private bool _showChanges = true;
    private bool _showSuggested = true;
    private Guid? _markUnchangedHoldId;

    // ---- MarkChanged tool ---------------------------------------------------------------------
    // The inverse of MarkUnchanged: a deliberate "this hold was swapped/turned/re-set" verdict that
    // flags the hold and the boulders using it for review. Server-side and immediate, so it is only
    // offered with nothing pending to save.
    private Guid? _markChangedHoldId;

    private ElementReference _containerRef;
    private ElementReference _viewportRef;

    // Normalized wall-region rectangle the read-only view is framed to (null = full photo / editing).
    private double[]? _frame;
    private string? _fitKey;
    private readonly ViewportZoomState _zoomState;
    private Guid? _selectedHoldId;
    private Guid? _shapeEditHoldId;
    private double _selectedRadius = 0.015;
    private HoldTouchupTool _mode => tools.Tool;

    // Holds whose outline "Reset shape to circle" removed and no later edit redrew. The save names
    // them, because a missing outline alone means "keep the stored one" (HoldEdit.FromEditorState).
    private readonly HashSet<Guid> circleResetIds = [];

    // wall-hold-drag.js finds this editor by the key on its .photo-editor and reports a finished
    // move to CommitHoldMove through the reference registered under it.
    private readonly string holdDragKey = Guid.NewGuid().ToString("N");
    private DotNetObjectReference<WallPhotoEditor>? holdDragRef;
    private int? _draggingBorderIdx;
    private bool _isDetecting;
    private HoldCategory _addCategory = HoldCategory.Hand;
    private string _addColor = "none";
    private HoldMaterial _addMaterial = HoldMaterial.PU;
    private bool _addOnKickboard;
    private string _paintColor = "yellow";
    private double _zoom => _zoomState.Zoom;
    private bool _showBorder = true;
    private bool _showNames;

    // The overlay preferences as they currently stand in the cookie. Seeded from the stored value on
    // init (or the defaults when there is none) so the first toggle is the first write.
    private WallViewPreference _savedViewPreference = WallViewPreference.Default;

    // Overlay (not a mode): badges holds that still miss information. See HoldCompleteness. The
    // criteria are chosen rather than fixed — the I key cycles off / colour / colour + sub-type —
    // because "missing a sub-type" is true of nearly every hand hold on a mature wall and would
    // otherwise badge the whole overlay into uselessness.
    private HoldCompletenessCriteria _incompleteCriteria = HoldCompletenessCriteria.None;
    private bool _showIncomplete => _incompleteCriteria != HoldCompletenessCriteria.None;
    private Guid? _revealNameHoldId;

    private Guid? _namingHoldId;
    private string _nameInput = string.Empty;

    private Dictionary<Guid, List<HoldUsageRef>>? _holdUsage;
    private Guid? _usageHoldId;
    private HoldTouchupTool _modeBeforeUsage = HoldTouchupTool.Add;

    /// <summary>The hold-usage view filter. A toggle, not a tool — but it parks the tool while on.</summary>
    private bool _showUsage;
    private double _shapePointRadius = 0.8;

    private readonly List<Hold> _addedHolds = [];
    private readonly HashSet<Guid> _updatedHoldIds = [];
    private readonly HashSet<Guid> _deletedHoldIds = [];

    // Holds the user has deliberately marked as physically changed, applied on save with everything
    // else. A DRAFT rather than the immediate server call the standalone Mark-changed tool makes,
    // because the moment you want it most is right after nudging the hold — and an immediate call is
    // exactly what forced the old button to hide itself while anything was pending.
    private readonly HashSet<Guid> _markChangedHoldIds = [];
    private List<Hold>? _snapshotHolds;
    private int _pendingChanges => _addedHolds.Count + _updatedHoldIds.Count + _deletedHoldIds.Count + _markChangedHoldIds.Count;

    private string PhotoUrl => !string.IsNullOrEmpty(ShareToken)
        ? $"/api/walls/{WallId}/photo?token={ShareToken}"
        : $"/api/walls/{WallId}/photo";

    private string EffectivePhotoUrl => PhotoUrlOverride ?? PhotoUrl;

    private static readonly HoldMaterial[] _materials = [HoldMaterial.PU, HoldMaterial.PE, HoldMaterial.DualTex, HoldMaterial.Wood];
    private static readonly HoldHandType[] _handTypes = [HoldHandType.Jug, HoldHandType.Pinch, HoldHandType.Crimp, HoldHandType.Pocket, HoldHandType.Sloper];
    private static string MaterialLabel(HoldMaterial m) => m == HoldMaterial.DualTex ? "DualTex" : m.ToString();

    // Handles are drawn in SVG user units, which the zoom scales up with the photo.
    // Divide their size by the zoom so they stay a constant on-screen size instead of
    // ballooning when zoomed in.
    // The upper clamp must track SCROLL_ZOOM_MAX in wwwroot/js/viewport.js (12.0); otherwise the
    // handles stop shrinking at the old 6x cap and are oversized for the rest of the range.
    // The new face leaves the zoom to css (BrowserSize) and always renders the size at zoom 1.
    private double HandleScale => HasNewFace ? 1.0 : 1.0 / Math.Clamp(_zoom, 0.5, 12.0);
}
