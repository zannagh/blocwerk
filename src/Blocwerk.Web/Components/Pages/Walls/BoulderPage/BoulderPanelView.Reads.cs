// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.HoldStacks;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Shared;
using Blocwerk.Web.State;

namespace Blocwerk.Web.Components.Pages.Walls.BoulderPage;

/// <content>What a load of the panels reads.</content>
internal sealed partial class BoulderPanelView
{
    // Null when a later load has begun meanwhile.
    private async Task<BoulderPanels?> ReadPanelsAsync(int load)
    {
        while (route.Boulder is not null)
        {
            // In the historic ("Then") view the boulder is drawn on the panels of ITS OWN generation, the photos its holds were
            // placed on. shown.RenderHolds are its holds translated onto that generation, so their panel ids are those rows' ids.
            var generation = route.Guest is null && shown.ShowHistoric ? shown.HistoricGeneration : null;
            var holds = shown.RenderHolds;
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
            if (onPanels.Count > 0 || generation is null || await shown.RendersOnCurrentPanelsAsync() != true)
            {
                return load == _panelLoads ? await PlaceHoldsAsync(generation, live, onPanels, GroupByPanel(onPanels, ids, centreId)) : null;
            }

            if (load != _panelLoads)
            {
                return null;
            }

            // Holds, frame and colour rule are all read off the generation on screen, so they move with it. Once only:
            // shown.ShowHistoric is false in the next round.
            shown.ShowHistoric = false;
            await shown.ResolveRenderHoldsAsync();
            await shown.LoadWallHoldsAsync();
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
            var panels = route.Guest is not null ? route.Guest.Panels
                : generation is { } gen ? await panelService.GetPanelsAsync(route.WallId, gen)
                : await panelService.GetPanelsAsync(route.WallId);
            return panels.Where(p => p.IsLive).ToList();
        }
        catch (Exception ex)
        {
            logger.LogFailedRead(ex, "panels", route);
            return null;
        }
    }

    // byPanel starts as the boulder's own holds on their home panels; twins linked across overlaps are added on top.
    private async Task<BoulderPanels> PlaceHoldsAsync(
        int? generation, List<WallPanelInfo> live, List<BoulderHoldAtGeneration> onPanels, Dictionary<Guid, List<PanelHold>> byPanel)
    {
        var types = new Dictionary<Guid, (HoldType Type, HoldUsage Usage)>();
        onPanels.ForEach(bh => types[bh.HoldId] = (bh.Type, bh.Usage));
        await twins.ExpandAsync(onPanels, byPanel, live, types);
        return new BoulderPanels(generation, live)
        {
            // Null when nothing was grouped: the viewer then asks LoadPanelHoldsAsync for the panel's own holds.
            HoldsByPanel = byPanel.Count == 0 ? null : byPanel.ToDictionary(kv => kv.Key, kv => (IReadOnlyList<PanelHold>)kv.Value),
            Types = types,
            Start = BoulderStartPanel.Of(live, id => byPanel.GetValueOrDefault(id)?.Count ?? 0),
            Compare = route.IsPublicGuest ? null : await LoadCompareAsync(live),
        };
    }

    /// <summary>
    /// The live panel a boulder hold renders on: its own home panel when that panel is live, or —
    /// for a hold with no panel id at all — the live CENTRE panel (Col 0, Row 0). Virtual holds are
    /// created through <c>WallService.AddHoldAsync</c>, which historically never stamped a panel, so
    /// without this fallback an existing virtual TOP silently vanishes from a multi-panel wall. Mirrors the editors'
    /// rule in BoulderCreate/BoulderRevise (<c>RefreshPickerHolds</c>) so viewer and editor agree.
    /// Null when the home panel isn't live and there is no centre panel — the hold is dropped, as before.
    /// </summary>
    private static Guid? RenderPanelId(Hold hold, HashSet<Guid> livePanelIds, Guid? centrePanelId)
    {
        if (hold.WallPanelId is { } pid)
        {
            return livePanelIds.Contains(pid) ? pid : null;
        }

        return centrePanelId;
    }

    private async Task<PanelCompare?> LoadCompareAsync(List<WallPanelInfo> livePanels)
    {
        if (route.Boulder is null || shown.ShowHistoric || shown.HistoricGeneration is not { } generation
            || !BoulderReviseRules.OfferGenerationToggle(true, route.Boulder.NeedsReview, route.Boulder.IsHistoric, shown.ShowHistoric)
            || !BoulderGenerationView.RendersOnPanels(
                livePanels, route.Boulder.BoulderHolds.Select(bh => new HoldPlacement(bh.Hold.WallPanelId, bh.Hold.Generation))))
        {
            return null;
        }

        try
        {
            var panels = (await panelService.GetPanelsAsync(route.WallId, generation)).Where(p => p.IsLive).ToList();
            List<BoulderHoldAtGeneration> holds = [.. await boulders.GetBoulderHoldsAtGenerationAsync(route.BoulderId, generation, route.ShareToken)];

            // No old holds, or no panel in the same place: there is nothing to lay side by side.
            if (holds.Count == 0 || !panels.Any(p => livePanels.Any(l => l.Col == p.Col && l.Row == p.Row)))
            {
                return null;
            }

            var panelIds = panels.Select(p => p.Id).ToHashSet();
            var centreId = BoulderGenerationView.CentrePanel(panels)?.Id;
            var onPanels = holds.Where(bh => RenderPanelId(bh.Hold, panelIds, centreId) is not null).ToList();
            var byPanel = GroupByPanel(onPanels, panelIds, centreId);
            var types = new Dictionary<Guid, (HoldType Type, HoldUsage Usage)>();
            onPanels.ForEach(bh => types[bh.HoldId] = (bh.Type, bh.Usage));
            await twins.ExpandAsync(onPanels, byPanel, panels, types);
            var missing = BoulderGenerationView.UntranslatedHoldCount(route.Boulder!.BoulderHolds.Select(bh => bh.HoldId), holds);
            return new PanelCompare(panels, byPanel, types, missing);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not load the comparison of boulder {BoulderId}", route.BoulderId);
            return null;
        }
    }

    private static Dictionary<Guid, List<PanelHold>> GroupByPanel(
        List<BoulderHoldAtGeneration> onPanels, HashSet<Guid> panelIds, Guid? centreId) =>
        onPanels
            .GroupBy(bh => RenderPanelId(bh.Hold, panelIds, centreId)!.Value)
            .ToDictionary(
                g => g.Key,
                g => HoldStackOrder.BackToFront(
                    g.Select(bh => new PanelHold(
                        bh.HoldId, bh.Hold.X, bh.Hold.Y, bh.Hold.Radius, bh.Hold.Color, bh.Hold.Category, bh.Hold.ShapePoints, bh.Hold.IsVirtual, bh.Hold.ShapeHoles,
                        bh.Hold.KeptUnconfirmedGeneration is not null, bh.Hold.StackedOnHoldId, bh.Hold.PullDx, bh.Hold.PullDy, bh.Hold.SqueezeDx, bh.Hold.SqueezeDy)),
                    h => h.Id,
                    h => h.StackedOn,
                    HoldBoxArea.Of));

    // start: the panel the viewer opens on. Somebody with a share link who is not signed in is given no panels and sees the
    // wall's one photo.
    private async Task<double?> ReadPhotoShapeAsync(WallPanelInfo? start, bool historic)
    {
        // The old single photo of an earlier generation is not in a panel or wall row.
        if (route.Boulder is null || (start is null && historic))
        {
            return null;
        }

        try
        {
            var shapes = route.Guest?.PhotoAspects ?? await photoShapes.AspectsAsync(route.WallId, start is null ? [] : [start.Id]);
            return !shapes.TryGetValue(start?.Id ?? route.WallId, out var aspect) ? null : start is null ? aspect * FrameAspect : aspect;
        }
        catch (Exception ex)
        {
            // The box is then sized by the script alone.
            logger.LogWarning(ex, "Could not read the photo shape of wall {WallId}", route.WallId);
            return null;
        }
    }

    // How much wider the framed region is than the whole photo, relative to its height (as bwViewport.fitBox computes it).
    private double FrameAspect => shown.Frame is [var left, var top, var right, var bottom] && right - left > 0.001 && bottom - top > 0.001
        ? (right - left) / (bottom - top)
        : 1;
}
