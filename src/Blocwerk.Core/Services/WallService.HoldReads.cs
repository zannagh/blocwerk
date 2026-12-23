// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Telemetry;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services;

public partial class WallService
{
    public async Task<List<Hold>> GetHoldsForGenerationAsync(Guid wallId, int generation)
    {
        using var op = BlocwerkMetrics.TimeOperation("Wall.GetHoldsForGeneration", wallId);
        try
        {
            // Same anonymous-kiosk allowance as GetWallAsync: a boulder set on an older generation
            // renders its schematic from that generation's holds, and the tablet must be able to
            // open such a boulder. The membership-filtered wall lookup below is what enforces
            // access, and it stays pinned to the kiosk's own wall.
            var viewerId = await ResolveViewerIdAsync(wallId);
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = viewerId;

            // Holds carry no query filter of their own, so the membership-filtered wall
            // lookup is what enforces access here.
            if (!await db.Walls.AnyAsync(w => w.Id == wallId))
            {
                throw new InvalidOperationException("Wall not found");
            }

            return await db.Holds
                .AsNoTracking()
                .Where(h => h.WallId == wallId && h.Generation == generation)
                .ToListAsync();
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    /// <summary>
    /// The ids of the panels currently LIVE — the latest-generation panel that still has a Photo at
    /// each (Col,Row) position. Mirrors <c>WallPanelService.GetPanelsAsync</c>'s dedup so a wall-level
    /// hold read shows exactly the holds on the panels the grid renders: after a subset promote this
    /// spans generations (an updated position at the new generation, an untouched one at its old
    /// generation) and never the superseded panel rows a re-shoot leaves behind.
    /// </summary>
    private static Task<List<Guid>> LoadLivePanelIdsAsync(BlocwerkDbContext db, Guid wallId) =>
        LiveWallHolds.LoadPanelIdsAsync(db, wallId);
}
