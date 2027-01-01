// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Helpers;
using Blocwerk.Web.Components.Shared;

namespace Blocwerk.Web.Components.Pages.Walls.BoulderPage;

/// <content>The wall behind the shown holds: its holds' places and the hashes of its photos.</content>
internal sealed partial class BoulderShownHolds
{
    private async Task LoadPhotoShasAsync()
    {
        try
        {
            LivePhotoSha = await assetHashes.WallPhotoAsync(route.WallId);
            historicPhotoSha = HistoricGeneration is { } g
                ? await assetHashes.WallPhotoAtGenerationAsync(route.WallId, route.ShareToken, g)
                : null;
        }
        catch (Exception ex)
        {
            // The legacy urls still work; only the content-addressed ones are lost.
            logger.LogWarning(ex, "Could not read the photo hashes of wall {WallId}", route.WallId);
            (LivePhotoSha, historicPhotoSha) = (null, null);
        }
    }

    public async Task LoadWallHoldsAsync()
    {
        wallHolds = route.Guest?.Wall.Holds.ToList() ?? await FetchWallHoldsAsync();
        ColorRuleHolds = route.Boulder is { FootColorOnly: { Length: > 0 } color } && wallHolds != null
            ? wallHolds.Where(h => h.Color == color && !HoldIds.Contains(h.Id)).ToList()
            : [];

        // Frame the photo view to the wall region (border if present, else the wall holds' bbox)
        // so the boulder isn't drowned in floor/ceiling. Null when there's nothing usable to frame.
        Frame = WallFraming.TryComputeFrame(route.Boulder?.Wall.BorderPoints, wallHolds);
    }

    private async Task<List<Hold>> FetchWallHoldsAsync()
    {
        // In the historic view the schematic must draw the generation the boulder's
        // holds belong to, or none of the highlighted ids would be in the list.
        if (ShowHistoric && HistoricGeneration is { } gen && string.IsNullOrEmpty(route.ShareToken))
        {
            return await cache.GetHoldsForGenerationAsync(route.WallId, gen);
        }

        if (ShowHistoric && HistoricGeneration.HasValue && route.Boulder != null)
        {
            // Anonymous share viewers can't query generations, so the boulder's own holds are the
            // whole schematic. They must be the TRANSLATED ones: HoldIds and FootHoldIds are
            // read off RenderHolds, so returning the raw current-generation rows here left the two
            // sets with no id in common and the share viewer's "Then" highlighted nothing at all.
            return RenderHolds.Select(bh => bh.Hold).ToList();
        }

        if (!string.IsNullOrEmpty(route.ShareToken))
        {
            return (await walls.GetWallByShareTokenAsync(route.ShareToken))?.Holds.ToList() ?? [];
        }

        // Where the holds are, not their outlines: the frame and the colour rule need nothing more, and reading 1000
        // outlines was most of this page's time on a big wall.
        return await walls.GetLiveHoldPlacesAsync(route.WallId);
    }
}
