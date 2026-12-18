// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Telemetry;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services;

/// <summary>The measured angles the wall page shows to everyone who sees the wall (<see cref="GetMeasuredAnglesAsync"/>).</summary>
public partial class WallService
{
    public async Task<IReadOnlyList<WallMeasuredAngle>> GetMeasuredAnglesAsync(Guid wallId, string? shareToken = null)
    {
        using var op = BlocwerkMetrics.TimeOperation("Wall.GetMeasuredAngles", wallId);
        try
        {
            // The gate of the wall read the page made, as in GetBoulderSetterNamesAsync: the share token for its own
            // wall, else the membership filter (or the anonymous kiosk on its wall, Guid.Empty).
            var isShare = !string.IsNullOrEmpty(shareToken);
            var viewerId = isShare ? Guid.Empty : await ResolveViewerIdAsync(wallId);
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = viewerId;
            var walls = isShare ? db.Walls.SharedWith(wallId, shareToken) : db.Walls.Where(w => w.Id == wallId);
            var wall = await walls
                .Select(w => new { w.UnderMaintenance, w.MaintenanceByUserId })
                .FirstOrDefaultAsync();

            // Update mode hides the wall from everyone but the admin who turned it on. A share viewer reads as nobody.
            if (wall is null || (wall.UnderMaintenance && wall.MaintenanceByUserId != viewerId))
            {
                return [];
            }

            var segments = await db.WallSegments.AsNoTracking()
                .Where(s => s.WallId == wallId && s.Kind == WallSegmentKind.Wall && s.MeasuredAngle != null)
                .OrderBy(s => s.SortOrder)
                .ThenBy(s => s.Id)
                .Select(s => new { s.Name, s.Angle, s.MeasuredAngle })
                .ToListAsync();
            // As stored: whoever shows it rounds it, once.
            return segments
                .Where(s => double.IsFinite(s.MeasuredAngle!.Value))
                .Select(s => new WallMeasuredAngle(s.Name, s.Angle, s.MeasuredAngle!.Value))
                .ToList();
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }
}
