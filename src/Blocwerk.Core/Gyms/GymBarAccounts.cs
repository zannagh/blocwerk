// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Gyms;

/// <summary>What happens to bars from a gym when an account is erased or merged into another. The caller saves.</summary>
internal static class GymBarAccounts
{
    /// <summary>The erased person's bars go, and their name from those they set, which stay.</summary>
    public static async Task EraseAsync(BlocwerkDbContext db, Guid userId, CancellationToken ct)
    {
        foreach (var bar in await db.GymBars.IgnoreQueryFilters().Where(b => b.UserId == userId || b.BarredById == userId).ToListAsync(ct))
        {
            bar.BarredById = bar.BarredById == userId ? null : bar.BarredById;
            if (bar.UserId == userId)
            {
                db.GymBars.Remove(bar);
            }
        }
    }

    /// <summary>The stricter one wins: whoever is barred with one of the two accounts is barred afterwards.</summary>
    public static async Task MergeAsync(BlocwerkDbContext db, Guid sourceUserId, Guid targetUserId)
    {
        var bars = await db.GymBars.IgnoreQueryFilters()
            .Where(b => b.UserId == sourceUserId || b.UserId == targetUserId || b.BarredById == sourceUserId).ToListAsync();
        foreach (var bar in bars)
        {
            bar.BarredById = bar.BarredById == sourceUserId ? targetUserId : bar.BarredById;
        }

        foreach (var source in bars.Where(b => b.UserId == sourceUserId))
        {
            db.GymBars.Remove(source);
            if (!bars.Exists(b => b.UserId == targetUserId && b.GymId == source.GymId))
            {
                db.GymBars.Add(new GymBar { GymId = source.GymId, UserId = targetUserId, BarredById = source.BarredById, FromKind = source.FromKind, CreatedAt = source.CreatedAt });
            }
        }
    }
}
