// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Telemetry;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services;

public partial class WallService
{
    public async Task<List<Hold>> GetLiveHoldPlacesAsync(Guid wallId)
    {
        using var op = BlocwerkMetrics.TimeOperation("Wall.GetLiveHoldPlaces", wallId);
        try
        {
            var viewerId = await ResolveViewerIdAsync(wallId);
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = viewerId;

            // Holds carry no query filter of their own: the membership-filtered wall lookup enforces access.
            var currentGeneration = await db.Walls.Where(w => w.Id == wallId).Select(w => (int?)w.CurrentGeneration).FirstOrDefaultAsync();
            if (currentGeneration is not { } generation)
            {
                throw new InvalidOperationException("Wall not found");
            }

            // The same live set as GetWallAsync, without the outlines: they are what makes reading a wall slow.
            var livePanelIds = await LoadLivePanelIdsAsync(db, wallId);
            return await db.Holds
                .AsNoTracking()
                .Where(h => h.WallId == wallId
                    && ((h.WallPanelId != null && livePanelIds.Contains(h.WallPanelId.Value))
                        || (h.WallPanelId == null && h.Generation == generation)
                        || h.Generation == generation + 1))
                .Select(h => new Hold { Id = h.Id, WallId = h.WallId, X = h.X, Y = h.Y, Radius = h.Radius, Color = h.Color, Generation = h.Generation })
                .ToListAsync();
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }
}
