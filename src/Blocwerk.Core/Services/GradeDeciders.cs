// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services;

/// <summary>
/// Who decides on a boulder's grade: its setters, the creator included. Only when none of them is left (deleted, suspended,
/// off the wall, a read-only guest, or the Ghost row) do the wall's admins decide, so no proposal stays open for good.
/// </summary>
internal static class GradeDeciders
{
    /// <summary>The boulder's setters who can still act on its wall.</summary>
    /// <param name="db">Any context; the filters are ignored, so a hidden setter still decides on their own boulder.</param>
    /// <param name="boulderId">The boulder.</param>
    /// <returns>Their ids; empty when none is left.</returns>
    public static async Task<List<Guid>> SettersAsync(BlocwerkDbContext db, Guid boulderId)
    {
        var boulder = await db.Boulders.IgnoreQueryFilters().AsNoTracking().Where(b => b.Id == boulderId)
            .Select(b => new { b.WallId, b.CreatedByUserId }).FirstOrDefaultAsync();
        if (boulder is null)
        {
            return [];
        }

        var ids = await db.BoulderSetters.IgnoreQueryFilters().Where(s => s.BoulderId == boulderId).Select(s => s.UserId).ToListAsync();
        ids.Add(boulder.CreatedByUserId);
        var wallId = boulder.WallId;
        return await db.Users.IgnoreQueryFilters().AsNoTracking()
            .Where(u => ids.Contains(u.Id) && u.Id != GhostUser.Id && u.DeletedAt == null && u.SuspendedAt == null)
            .Where(u => db.WallMembers.Any(m => m.WallId == wallId && m.UserId == u.Id && m.Role != WallRole.Guest)
                || db.Walls.Any(w => w.Id == wallId && (w.OwnerId == u.Id || db.GymMembers.Any(g => g.GymId == w.GymId && g.UserId == u.Id))))
            .Select(u => u.Id)
            .ToListAsync();
    }

    /// <summary>Whether <paramref name="userId"/> decides on a proposal by <paramref name="proposerId"/>.</summary>
    /// <param name="db">The caller's context.</param>
    /// <param name="wallId">The boulder's wall.</param>
    /// <param name="boulderId">The boulder.</param>
    /// <param name="userId">The person who wants to decide.</param>
    /// <param name="proposerId">Who proposed the grade, or null when nothing is open.</param>
    /// <returns>True for a setter; for a wall admin only when no setter is left and the proposal is somebody else's.</returns>
    public static async Task<bool> MayDecideAsync(BlocwerkDbContext db, Guid wallId, Guid boulderId, Guid userId, Guid? proposerId)
    {
        var setters = await SettersAsync(db, boulderId);
        return setters.Count > 0
            ? setters.Contains(userId)
            : proposerId != userId && await WallAdminGuard.IsWallAdminAsync(db, wallId, userId, CancellationToken.None);
    }
}
