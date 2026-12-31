// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Allowances;

/// <summary>Home wall requests when an account is erased or merged. The caller saves.</summary>
internal static class WallRequestAccounts
{
    /// <summary>What they asked goes with them, and their name from what they decided.</summary>
    public static async Task EraseAsync(BlocwerkDbContext db, Guid userId, CancellationToken ct)
    {
        foreach (var request in await db.WallRequests.IgnoreQueryFilters().Where(r => r.UserId == userId || r.DecidedByUserId == userId).ToListAsync(ct))
        {
            request.DecidedByUserId = request.DecidedByUserId == userId ? null : request.DecidedByUserId;
            if (request.UserId == userId)
            {
                db.WallRequests.Remove(request);
            }
        }
    }

    /// <summary>The source's requests become the target's; of two waiting ones the target's stays.</summary>
    public static async Task MergeAsync(BlocwerkDbContext db, Guid sourceUserId, Guid targetUserId)
    {
        var all = db.WallRequests.IgnoreQueryFilters();
        var targetWaits = await all.AnyAsync(r => r.UserId == targetUserId && r.Status == WallRequestStatus.Pending);
        foreach (var request in await all.Where(r => r.UserId == sourceUserId || r.DecidedByUserId == sourceUserId).ToListAsync())
        {
            if (targetWaits && request.UserId == sourceUserId && request.Status == WallRequestStatus.Pending)
            {
                db.WallRequests.Remove(request);
                continue;
            }

            request.UserId = request.UserId == sourceUserId ? targetUserId : request.UserId;
            request.DecidedByUserId = request.DecidedByUserId == sourceUserId ? targetUserId : request.DecidedByUserId;
        }
    }
}
