// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Shared.Ui.Overlay;
using Blocwerk.Web.Components.Shared;

namespace Blocwerk.Web.Components.Pages.Walls.BoulderPage;

/// <summary>
/// The panels, the boulder's holds on them and the comparison. They are read aside and put in place in one go: until then,
/// and when the panels cannot be read again, the page keeps showing what it has.
/// </summary>
internal sealed partial class BoulderPanelView(
    IBoulderPageRoute route, BoulderShownHolds shown, IBoulderService boulders, IWallPanelService panelService,
    IPhotoShapeReader photoShapes, ILogger logger)
{
    private readonly LinkedHoldTwins twins = new(route, panelService, logger);

    // What the panels in place were read for; null while there are none.
    private (Guid BoulderId, int? Generation)? _panelsOf;
    private int _panelLoads;
    private double? _photoAspect;
    private Dictionary<Guid, (HoldType Type, HoldUsage Usage)> _highlightedHoldTypes = new();

    // INVARIANT: HoldsByPanel is NULL whenever it would otherwise be EMPTY — never an empty
    // dictionary. MultiPanelViewer treats a non-null HoldsByPanel as the whole truth and short-
    // circuits its HoldsProvider, so an empty-but-not-null one renders the photo with NO holds on it:
    // the blank boulder page, twice now. Null instead lets the viewer fall back to LoadPanelHoldsAsync
    // and draw the panel's own holds, so no failure, ordering bug or empty translation can blank the
    // overlay. Every assignment below holds this up; keep it that way.
    public Dictionary<Guid, IReadOnlyList<PanelHold>>? HoldsByPanel { get; private set; }

    /// <summary>Gets the wall's live panels; none leaves the page with the wall's single photo.</summary>
    public List<WallPanelInfo> Live { get; private set; } = [];

    /// <summary>Gets the panels that carry a marked hold: the arrows' targets.</summary>
    public HashSet<Guid> HighlightedPanelIds { get; private set; } = [];

    // A hold linked across two overlapping panels is one physical hold: when a boulder uses it we also light its twin(s)
    // on the other panel(s), so the marked set is expanded over the boulder's own holds, with its type and usage.
    public HashSet<Guid> HighlightedHoldIds { get; private set; } = [];

    public int StartCol { get; private set; }

    public int StartRow { get; private set; }

    /// <summary>Gets what is laid side by side; null while nothing can be compared, and the page then keeps the Then / Now buttons.</summary>
    public PanelCompare? Compare { get; private set; }

    // Bumped when LoadAsync has put ANOTHER state of the wall in place — see the @key on MultiPanelViewer. It is the only
    // thing that key may depend on: it changes when the panel data on screen has ALREADY changed, whereas intent state
    // (ShowHistoric) changes one render too early.
    public int Epoch { get; private set; }

    /// <summary>Gets what tells the viewer that the same state of the wall was read again: it takes the new holds and photos in place.</summary>
    public int Version { get; private set; }

    // On the slot around the photo, never on the viewport: the script writes that one's style, and Blazor would wipe it.
    public string? PhotoShapeStyle => _photoAspect is { } aspect
        ? $"--photo-aspect:{aspect.ToString("0.#####", CultureInfo.InvariantCulture)}"
        : null;

    // Another boulder, wall or share link: nothing of the old one stays, and a load still running for it lands nowhere.
    public void Forget()
    {
        _panelLoads++;
        _panelsOf = null;
        ShowPanels(new BoulderPanels(null, []), aspect: null);
    }

    /// <summary>
    /// Loads what the multi-image viewer needs. Of two loads at once the later one counts. Panels that cannot be read leave
    /// the view as it is, or, when there is none of this state yet, the single photo (UsingMultiPanel on the page).
    /// </summary>
    public async Task LoadAsync()
    {
        var load = ++_panelLoads;
        var panels = await ReadPanelsAsync(load);
        if (panels is null || load != _panelLoads)
        {
            return;
        }

        // What was read, not shown.ShowHistoric: that one says what the user wants next.
        var panelsOf = (route.BoulderId, panels.Generation);
        var again = _panelsOf == panelsOf;
        if (again && panels.Failed)
        {
            return;
        }

        var start = panels.Start ?? panels.Live.FirstOrDefault(p => p is { Col: 0, Row: 0 }) ?? panels.Live.FirstOrDefault();
        var aspect = await ReadPhotoShapeAsync(start, panels.Generation is not null);
        if (load != _panelLoads)
        {
            return;
        }

        ShowPanels(panels, aspect ?? (again ? _photoAspect : null));
        _panelsOf = panelsOf;
        if (again)
        {
            Version++;
        }
        else
        {
            Epoch++;
        }
    }

    // On a panel with this boulder's holds, in the "Then" view or on the slider's "Then" side.
    public bool ThenPhotoRemoved =>
        Live.Any(p => p.PhotoRemoved && HighlightedPanelIds.Contains(p.Id))
        || (Compare is { } then && then.Panels.Any(p => p.PhotoRemoved && then.HoldsByPanel.ContainsKey(p.Id)));

    private void ShowPanels(BoulderPanels panels, double? aspect)
    {
        Live = panels.Live;
        HoldsByPanel = panels.HoldsByPanel;

        // Every hold in there is a marked one (the boulder's own or a linked twin), so these are the arrows' targets.
        HighlightedPanelIds = panels.HoldsByPanel?.Keys.ToHashSet() ?? [];
        _highlightedHoldTypes = panels.Types;
        HighlightedHoldIds = [.. panels.Types.Keys];
        (StartCol, StartRow) = (panels.Start?.Col ?? 0, panels.Start?.Row ?? 0);
        Compare = panels.Compare;
        _photoAspect = aspect;
    }

    /// <summary>
    /// True when one of the panels carrying this boulder's holds lags the wall's current generation
    /// (a sibling panel was updated ahead of it). Derived from the same per-panel outdated flag the
    /// wall view badges; drives a subtle "awaiting update" note on the boulder's photo.
    /// Suppressed in the historic view: there every returned row is older than the wall's current
    /// generation BY CONSTRUCTION, so the note would fire unconditionally. It is a nudge about a
    /// panel lagging TODAY's wall, which says nothing while an old generation is shown on purpose.
    /// </summary>
    public bool OnOutdatedPanel =>
        !shown.ShowHistoric && Live.Any(p => p.IsOutdated && HighlightedPanelIds.Contains(p.Id));

    /// <summary>
    /// The panel holds the multi-image viewer falls back to when <see cref="HoldsByPanel"/> is null (see
    /// the invariant on that property). Context only — none of these are highlighted — but a photo with
    /// the wall's holds on it beats the bare photo that the empty-dictionary short-circuit produced.
    /// Returns nothing rather than throwing for a viewer who may not enumerate panel holds.
    /// </summary>
    public async Task<IReadOnlyList<PanelHold>> LoadPanelHoldsAsync(Guid panelId)
    {
        try
        {
            return route.Guest?.OnPanel(panelId) ?? await panelService.GetPanelHoldsAsync(route.WallId, panelId, includeStaged: false);
        }
        catch (Exception ex)
        {
            logger.LogFailedRead(ex, "panel holds", route);
            return [];
        }
    }

    /// <summary>The fill/stroke a highlighted hold is drawn in (a boulder hold or a linked twin),
    /// matching the single-image photo view. Twin ids resolve to the source hold's boulder colour.</summary>
    public (string Fill, string Stroke) HoldColorOf(Guid holdId) =>
        _highlightedHoldTypes.TryGetValue(holdId, out var t)
            ? (BoulderHoldColors.FillFor(t.Type, t.Usage), BoulderHoldColors.Outline(t.Type, t.Usage))
            : (BoulderHoldColors.Fill(HoldType.Normal), BoulderHoldColors.Normal);
}
