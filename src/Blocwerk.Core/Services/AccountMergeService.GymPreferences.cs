// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services;

/// <summary>The starred gyms and the remembered map filters in a merge.</summary>
public partial class AccountMergeService
{
    // Both accounts' stars are kept; a gym both starred is one row, with the earlier time. The filter is one per gym: the
    // target's stays, the source's moves only to a gym where the target has none, and the rest goes.
    private static async Task MoveGymPreferencesAsync(BlocwerkDbContext db, Guid sourceUserId, Guid targetUserId)
    {
        var stars = await db.GymFavourites.Where(f => f.UserId == sourceUserId || f.UserId == targetUserId).ToListAsync();
        var kept = stars.Where(f => f.UserId == targetUserId).ToDictionary(f => f.GymId);
        foreach (var star in stars.Where(f => f.UserId == sourceUserId))
        {
            if (!kept.TryGetValue(star.GymId, out var own))
            {
                star.UserId = targetUserId;
                continue;
            }

            own.CreatedAt = star.CreatedAt < own.CreatedAt ? star.CreatedAt : own.CreatedAt;
            db.GymFavourites.Remove(star);
        }

        var memories = await db.GymMapFilterMemories.Where(m => m.UserId == sourceUserId || m.UserId == targetUserId).ToListAsync();
        var held = memories.Where(m => m.UserId == targetUserId).Select(m => m.GymId).ToHashSet();
        foreach (var memory in memories.Where(m => m.UserId == sourceUserId))
        {
            if (held.Contains(memory.GymId))
            {
                db.GymMapFilterMemories.Remove(memory);
            }
            else
            {
                memory.UserId = targetUserId;
            }
        }

        await db.SaveChangesAsync();
    }
}
