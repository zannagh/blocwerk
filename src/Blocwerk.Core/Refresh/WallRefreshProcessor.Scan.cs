// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Refresh;

/// <summary>A scan update's run: its panels are staged already, so it only matches and opens the confirm screen.</summary>
public sealed partial class WallRefreshProcessor
{
    private async Task StageScanAsync(WallRefresh refresh, WallRefreshActors actors, CancellationToken ct)
    {
        List<BigUpdatePhoto> panels;
        await using (var db = dbContextFactory.CreateDbContext())
        {
            var generation = await db.WallUpdateSessions
                .Where(s => s.Id == refresh.UpdateSessionId && s.Status == WallUpdateSessionStatus.Open)
                .Select(s => (int?)s.StagedGeneration)
                .FirstOrDefaultAsync(ct)
                ?? throw new UserFacingException("This update was replaced or discarded.");
            var positions = await db.WallPanels
                .Where(p => p.WallId == refresh.WallId && p.Generation == generation && p.StagedPhoto != null)
                .OrderBy(p => p.Row).ThenBy(p => p.Col)
                .Select(p => new { p.Col, p.Row })
                .ToListAsync(ct);

            // The staging is adopted, never repeated: only the positions are used.
            panels = positions.Select(p => new BigUpdatePhoto([], "image/jpeg", p.Col, p.Row)).ToList();
        }

        await SaveAsync(refresh, r => RefreshTimeline.Set(r, RefreshTimeline.Capture, RefreshStepState.Skipped, "The photos come with a 3D scan"), ct);
        await StagePanelsAsync(refresh, actors, panels, ct);
    }
}
