// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services.HoldProducts;

namespace Blocwerk.Web.Controllers;

/// <summary>Reading a panel's holds.</summary>
public sealed partial class DevicePanelHoldsController
{
    /// <summary>The panel's live holds, each with what the last wall update did to it (one lineage query for the panel).</summary>
    private async Task<List<DevicePanelHold>> ReadHoldsAsync(Guid wallId, Guid panelId)
    {
        var holds = await panels.GetPanelHoldEntitiesAsync(wallId, panelId);
        var carried = await panels.GetCarriedHoldsAsync(wallId, [.. holds.Select(h => h.Id)]);
        var products = new Dictionary<Guid, HoldProductView?>();
        foreach (var id in holds.Select(h => h.HoldProductId).OfType<Guid>().Distinct())
        {
            products[id] = await wallProducts.GetAsync(wallId, id);
        }

        return [.. holds.Select(h => DevicePanelHold.From(
            h, DevicePanelHoldChange.Of(h, carried), h.HoldProductId is { } p ? products.GetValueOrDefault(p) : null))];
    }
}
