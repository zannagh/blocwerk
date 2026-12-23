// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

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
}
