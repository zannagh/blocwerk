// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.Scan.Processing;
using Blocwerk.Core.Data;
using Blocwerk.Core.Refresh;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.LookOver;

/// <summary>A new wall whose first scan went live by itself: its holds were never shown to anybody in a review.</summary>
public sealed partial class WallLookOverService
{
    /// <summary>The wall's live holds when its only update applied by itself; null after any other update.</summary>
    private static async Task<int?> UncheckedHoldsAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct)
    {
        if (!await db.Walls.IgnoreQueryFilters().AnyAsync(w => w.Id == wallId && w.CurrentGeneration == 1 && w.LookOverGeneration == 1, ct))
        {
            return null;
        }

        var runs = await db.WallRefreshes.AsNoTracking()
            .Where(r => r.WallId == wallId && r.SummaryJson != null
                && db.WallUpdateSessions.Any(s => s.Id == r.UpdateSessionId && s.StagedGeneration == 1 && s.Status == Enums.WallUpdateSessionStatus.Promoted))
            .ToListAsync(ct);
        return runs.Any(r => RefreshTimeline.Summary(r)?.AppliedByItself == true)
            ? await LiveWallHolds.Query(db, wallId, 1, await LiveWallHolds.LoadPanelIdsAsync(db, wallId, ct)).CountAsync(ct) // An installation admin need not be a member.
            : null;
    }

    /// <summary>What to say about the wall's active model when nobody confirmed it; null for a confirmed, corrected or uploaded one.</summary>
    private static async Task<WallUncheckedModel?> UncheckedModelAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct)
    {
        var json = await db.WallGeometryModels.IgnoreQueryFilters().AsNoTracking()
            .Where(m => m.WallId == wallId && m.IsActive && m.Notes != null && m.Notes.Contains(ScanResultImporter.ByItselfNote))
            .Select(m => m.Json).FirstOrDefaultAsync(ct);
        if (json is null || WallGlyphService.ParseAndValidate(json).Document is not { } document)
        {
            return null;
        }

        var angles = await db.WallSegments.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.WallId == wallId && s.MarkerSegmentIndex != null)
            .Select(s => new { Index = s.MarkerSegmentIndex!.Value, s.Angle }).ToListAsync(ct);
        var used = await db.Boulders.IgnoreQueryFilters().AnyAsync(b => b.WallId == wallId, ct);
        return WallUncheckedModel.From(json, document, angles.GroupBy(a => a.Index).ToDictionary(g => g.Key, g => g.First().Angle), !used);
    }
}
