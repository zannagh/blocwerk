// <copyright file="BoulderDetail.Compare.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.HoldStacks;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Shared;
using Blocwerk.Web.State;

namespace Blocwerk.Web.Components.Pages.Walls;

/// <summary>
/// The comparison slider of a boulder that needs a review: next to the state the page shows ("Now", or "Then" for a
/// boulder frozen on the old wall) it loads the other one once, so dragging the line reloads nothing.
/// </summary>
public partial class BoulderDetail
{
    // Null while nothing can be compared; the page then keeps the Then / Now buttons.
    private PanelCompare? _compare;

    private async Task<PanelCompare?> LoadCompareAsync()
    {
        if (_boulder is null || _historicGeneration is not { } generation
            || !BoulderReviseRules.OfferGenerationToggle(true, _boulder.NeedsReview, _boulder.IsHistoric, _showHistoric))
        {
            return null;
        }

        var otherIsThen = !_showHistoric;
        try
        {
            var panels = (otherIsThen
                    ? await WallPanelService.GetPanelsAsync(WallId, generation)
                    : await WallPanelService.GetPanelsAsync(WallId))
                .Where(p => p.IsLive)
                .ToList();
            var holds = otherIsThen
                ? [.. await BoulderService.GetBoulderHoldsAtGenerationAsync(BoulderId, generation, ShareToken)]
                : _boulder.BoulderHolds.Select(bh => new BoulderHoldAtGeneration(bh.Hold, bh.Type, bh.Usage)).ToList();

            // No old holds, or no panel in the same place: there is nothing to lay side by side.
            if (holds.Count == 0 || !panels.Any(p => _livePanels.Any(l => l.Col == p.Col && l.Row == p.Row)))
            {
                return null;
            }

            var panelIds = panels.Select(p => p.Id).ToHashSet();
            var centreId = BoulderGenerationView.CentrePanel(panels)?.Id;
            var onPanels = holds.Where(bh => RenderPanelId(bh.Hold, panelIds, centreId) is not null).ToList();
            var byPanel = GroupByPanel(onPanels, panelIds, centreId);
            var types = new Dictionary<Guid, (HoldType Type, HoldUsage Usage)>();
            onPanels.ForEach(bh => types[bh.HoldId] = (bh.Type, bh.Usage));
            await ExpandLinkedTwinsAsync(onPanels, byPanel, panels, types);
            var missing = otherIsThen
                ? BoulderGenerationView.UntranslatedHoldCount(_boulder.BoulderHolds.Select(bh => bh.HoldId), holds)
                : 0;
            return new PanelCompare(otherIsThen, panels, byPanel, types, missing);
        }
        catch (Exception ex)
        {
            Logger.LogWarning(ex, "Could not load the comparison of boulder {BoulderId}", BoulderId);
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
                        bh.Hold.KeptUnconfirmedGeneration is not null, bh.Hold.StackedOnHoldId)),
                    h => h.Id,
                    h => h.StackedOn).ToList());
}
