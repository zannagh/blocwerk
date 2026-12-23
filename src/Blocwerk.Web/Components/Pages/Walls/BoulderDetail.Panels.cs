// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.HoldStacks;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Shared;

namespace Blocwerk.Web.Components.Pages.Walls;

/// <content>
/// The panels, the boulder's holds on them and the comparison. They are read aside and put in place in one go: until then,
/// and when the panels cannot be read again, the page keeps showing what it has.
/// </content>
public partial class BoulderDetail
{
    // Tells the viewer that the same state of the wall was read again: it takes the new holds and photos in place.
    private int _panelsVersion;

    // What the panels in place were read for; null while there are none.
    private (Guid BoulderId, int? Generation)? _panelsOf;
    private int _panelLoads;
    private int _boulderReads;
    private int _boulderLanded;

    // Another boulder, wall or share link: nothing of the old one stays, and a load still running for it lands nowhere.
    private void ForgetPanels()
    {
        _panelLoads++;
        _panelsOf = null;
        ShowPanels(new BoulderPanels(null, []), aspect: null);
    }

    /// <summary>
    /// Loads what the multi-image viewer needs. Of two loads at once the later one counts. Panels that cannot be read leave
    /// the view as it is, or, when there is none of this state yet, the single photo (<see cref="UsingMultiPanel"/>).
    /// </summary>
    private async Task LoadPanelData()
    {
        var load = ++_panelLoads;
        var panels = await ReadPanelsAsync(load);
        if (panels is null || load != _panelLoads)
        {
            return;
        }

        // What was read, not _showHistoric: that one says what the user wants next.
        var panelsOf = (BoulderId, panels.Generation);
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
            _panelsVersion++;
        }
        else
        {
            _viewEpoch++;
        }
    }

    // On a panel with this boulder's holds, in the "Then" view or on the slider's "Then" side.
    private bool ThenPhotoRemoved =>
        _livePanels.Any(p => p.PhotoRemoved && _highlightedPanelIds.Contains(p.Id))
        || (_compare is { } then && then.Panels.Any(p => p.PhotoRemoved && then.HoldsByPanel.ContainsKey(p.Id)));

    private void ShowPanels(BoulderPanels panels, double? aspect)
    {
        _livePanels = panels.Live;
        _holdsByPanel = panels.HoldsByPanel;

        // Every hold in there is a marked one (the boulder's own or a linked twin), so these are the arrows' targets.
        _highlightedPanelIds = panels.HoldsByPanel?.Keys.ToHashSet() ?? [];
        _highlightedHoldTypes = panels.Types;
        _highlightedHoldIds = [.. panels.Types.Keys];
        (_startPanelCol, _startPanelRow) = (panels.Start?.Col ?? 0, panels.Start?.Row ?? 0);
        _compare = panels.Compare;
        _photoAspect = aspect;
    }

    // Null when a later load has begun meanwhile.
    private async Task<BoulderPanels?> ReadPanelsAsync(int load)
    {
        while (_boulder is not null)
        {
            // In the historic ("Then") view the boulder is drawn on the panels of ITS OWN generation, the photos its holds were
            // placed on. _renderHolds are its holds translated onto that generation, so their panel ids are those rows' ids.
            var generation = GuestPage is null && _showHistoric ? _historicGeneration : null;
            var holds = _renderHolds;
            if (await ReadLivePanelsAsync(generation) is not { } live)
            {
                return new BoulderPanels(generation, []) { Failed = true };
            }

            var ids = live.Select(p => p.Id).ToHashSet();

            // Explicitly tie-broken (newest generation, then smallest id): a panel list can carry more than one row at (0,0).
            var centreId = BoulderGenerationView.CentrePanel(live)?.Id;
            var onPanels = holds.Where(bh => RenderPanelId(bh.Hold, ids, centreId) is not null).ToList();

            // Nothing lands on the historic panels, and today's wall has been CONFIRMED able to draw the boulder: only then is
            // "Now" an improvement. For a frozen boulder it is not, it would only move the blank page to the other view.
            if (onPanels.Count > 0 || generation is null || await RendersOnCurrentPanelsAsync() != true)
            {
                return load == _panelLoads ? await PlaceHoldsAsync(generation, live, onPanels, GroupByPanel(onPanels, ids, centreId)) : null;
            }

            if (load != _panelLoads)
            {
                return null;
            }

            // Holds, frame and colour rule are all read off the generation on screen, so they move with it. Once only:
            // _showHistoric is false in the next round.
            _showHistoric = false;
            await ResolveRenderHoldsAsync();
            await LoadWallHolds();
            if (load != _panelLoads)
            {
                return null;
            }
        }

        return new BoulderPanels(null, []);
    }

    private async Task<List<WallPanelInfo>?> ReadLivePanelsAsync(int? generation)
    {
        try
        {
            var panels = GuestPage is not null ? GuestPage.Panels
                : generation is { } gen ? await WallPanelService.GetPanelsAsync(WallId, gen)
                : await WallPanelService.GetPanelsAsync(WallId);
            return panels.Where(p => p.IsLive).ToList();
        }
        catch (Exception ex)
        {
            LogFailedRead(ex, "panels");
            return null;
        }
    }

    // byPanel starts as the boulder's own holds on their home panels; twins linked across overlaps are added on top.
    private async Task<BoulderPanels> PlaceHoldsAsync(
        int? generation, List<WallPanelInfo> live, List<BoulderHoldAtGeneration> onPanels, Dictionary<Guid, List<PanelHold>> byPanel)
    {
        var types = new Dictionary<Guid, (HoldType Type, HoldUsage Usage)>();
        onPanels.ForEach(bh => types[bh.HoldId] = (bh.Type, bh.Usage));
        await ExpandLinkedTwinsAsync(onPanels, byPanel, live, types);
        return new BoulderPanels(generation, live)
        {
            // Null when nothing was grouped: the viewer then asks LoadPanelHoldsAsync for the panel's own holds.
            HoldsByPanel = byPanel.Count == 0 ? null : byPanel.ToDictionary(kv => kv.Key, kv => (IReadOnlyList<PanelHold>)kv.Value),
            Types = types,
            Start = BoulderStartPanel.Of(live, id => byPanel.GetValueOrDefault(id)?.Count ?? 0),
            Compare = IsPublicGuest ? null : await LoadCompareAsync(live),
        };
    }
}
