// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Allowances;

/// <content>One waiting request in full.</content>
public sealed partial class WallAllowanceService
{
    /// <inheritdoc />
    public async Task<WallRequestDetail?> DetailAsync(Guid requestId, CancellationToken ct = default)
    {
        var (db, _) = await OpenAdminAsync(ct);
        await using var held = db;
        var row = await db.WallRequests.IgnoreQueryFilters().AsNoTracking().Include(r => r.User)
            .FirstOrDefaultAsync(r => r.Id == requestId && r.Status == WallRequestStatus.Pending, ct);
        if (row is null)
        {
            return null;
        }

        var walls = await db.Walls.IgnoreQueryFilters().OnlyBoards()
            .Where(w => w.OwnerId == row.UserId && w.GymId == null && !w.IsDemo)
            .OrderBy(w => w.Name)
            .Select(w => new { w.Id, w.Name })
            .ToListAsync(ct);
        var used = new List<WallRequestWall>();
        foreach (var wall in walls)
        {
            var boulders = await db.Boulders.IgnoreQueryFilters().CountAsync(b => b.WallId == wall.Id, ct);
            var last = await db.Attempts.IgnoreQueryFilters().Where(a => a.Boulder.WallId == wall.Id)
                .OrderByDescending(a => a.Timestamp).Select(a => (DateTimeOffset?)a.Timestamp).FirstOrDefaultAsync(ct);
            used.Add(new WallRequestWall(wall.Name, boulders, last));
        }

        var view = View(row) with { AskedBy = row.User.Name, HomeWalls = walls.Count };
        return new WallRequestDetail(view, row.User.CreatedAt, used);
    }
}
