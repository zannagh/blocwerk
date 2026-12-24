// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Public;
using Blocwerk.Core.Telemetry;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services;

public partial class WallService
{
    public async Task<Wall?> GetWallByShareTokenAsync(string shareToken)
    {
        using var op = BlocwerkMetrics.TimeOperation("Wall.GetByShareToken");
        try
        {
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = Guid.Empty;

            // Slim row (no photo blobs), attached so the explicit loads fix up the graph like Include did.
            var wall = await db.Walls
                .SharedWith(shareToken)
                .WithoutPhotos()
                .FirstOrDefaultAsync();

            if (wall != null)
            {
                // A share viewer looks; they do not get the invite, which is its own token.
                wall.JoinToken = null;
                db.Attach(wall);
                await db.WithoutHidden(db.WallMembers.Where(m => m.WallId == wall.Id)).ToListAsync();
                await db.Holds.Where(h => h.WallId == wall.Id).ToListAsync();
                await LoadActiveBouldersAsync(db, wall.Id, includeDrafts: false);

                // Live holds only for a share viewer — no in-flight staged rows. As in GetWallAsync the
                // live set spans generations after a subset promote, so filter by the latest live panel
                // per position (plus legacy null-panel holds at the current generation) rather than a
                // bare "== CurrentGeneration", which would drop an un-updated panel's holds.
                var livePanelIds = await LoadLivePanelIdsAsync(db, wall.Id);
                wall.Holds = wall.Holds
                    .Where(h => (h.WallPanelId is { } pid && livePanelIds.Contains(pid))
                        || (h.WallPanelId is null && h.Generation == wall.CurrentGeneration))
                    .ToList();
                await MaskSettersAsync(db, wall, shareLink: true);
            }

            return wall;
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    public async Task<Dictionary<Guid, List<string>>> GetBoulderSetterNamesAsync(Guid wallId, string? shareToken = null)
    {
        using var op = BlocwerkMetrics.TimeOperation("Wall.GetBoulderSetterNames", wallId);
        try
        {
            // Same gate as the wall read the page made: the share token for its own wall, else the membership filter
            // (or the anonymous kiosk on its wall, Guid.Empty). Drafts' setters only for a member, as drafts are.
            var isShare = !string.IsNullOrEmpty(shareToken);
            var viewerId = isShare ? Guid.Empty : await ResolveViewerIdAsync(wallId);
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = viewerId;
            var visible = isShare
                ? (await WallReadGrants.ForShareTokenAsync(db.Walls, wallId, shareToken)).IsGranted
                : await db.Walls.AnyAsync(w => w.Id == wallId);
            if (!visible)
            {
                return [];
            }

            if (viewerId == Guid.Empty && await PublicWallSetters.ApplyAsync(db, wallId, _kioskContext, isShare, _currentUserService))
            {
                return (await PublicSetterCredits.LoadAsync(db, wallId, default)).Bylines.ToDictionary(b => b.Key, b => new List<string> { b.Value });
            }

            return await BoulderSetterNames.LoadForWallAsync(db, wallId, includeDrafts: viewerId != Guid.Empty);
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }
}
