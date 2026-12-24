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
/// The comparison slider of a boulder that needs a review: next to "Now" it loads the "Then" state once, so dragging the
/// line reloads nothing. A boulder none of whose holds are on today's panels has no slider (its "Now" side would be
/// empty) and keeps the Then / Now buttons.
/// </summary>
public partial class BoulderDetail
{
    // Null while nothing can be compared; the page then keeps the Then / Now buttons.
    private PanelCompare? _compare;

    private async Task<PanelCompare?> LoadCompareAsync(List<WallPanelInfo> livePanels)
    {
        if (_boulder is null || _showHistoric || _historicGeneration is not { } generation
            || !BoulderReviseRules.OfferGenerationToggle(true, _boulder.NeedsReview, _boulder.IsHistoric, _showHistoric)
            || !BoulderGenerationView.RendersOnPanels(
                livePanels, _boulder.BoulderHolds.Select(bh => new HoldPlacement(bh.Hold.WallPanelId, bh.Hold.Generation))))
        {
            return null;
        }

        try
        {
            var panels = (await WallPanelService.GetPanelsAsync(WallId, generation)).Where(p => p.IsLive).ToList();
            List<BoulderHoldAtGeneration> holds = [.. await BoulderService.GetBoulderHoldsAtGenerationAsync(BoulderId, generation, ShareToken)];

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
            await ExpandLinkedTwinsAsync(onPanels, byPanel, panels, types);
            var missing = BoulderGenerationView.UntranslatedHoldCount(_boulder.BoulderHolds.Select(bh => bh.HoldId), holds);
            return new PanelCompare(panels, byPanel, types, missing);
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
                        bh.Hold.KeptUnconfirmedGeneration is not null, bh.Hold.StackedOnHoldId, bh.Hold.PullDx, bh.Hold.PullDy, bh.Hold.SqueezeDx, bh.Hold.SqueezeDy)),
                    h => h.Id,
                    h => h.StackedOn,
                    HoldBoxArea.Of));
}
