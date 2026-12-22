// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Access;

/// <summary>The one answer to "is this user a read-only guest there?", for the guard and the paths that cannot use it.</summary>
public static class GuestAccess
{
    /// <summary>
    /// The walls <paramref name="userId"/> is a guest of. A role in the wall's gym wins over a guest row on the wall
    /// (<see cref="GymWallAccess.Effective"/>): a gym's admin or moderator is never read-only on its walls.
    /// </summary>
    public static IQueryable<Guid> GuestWalls(BlocwerkDbContext db, Guid userId) =>
        db.WallMembers.IgnoreQueryFilters().AsNoTracking()
            .Where(m => m.UserId == userId && m.Role == WallRole.Guest
                && !db.GymMembers.IgnoreQueryFilters().Any(g => g.UserId == userId && g.GymId == m.Wall.GymId))
            .Select(m => m.WallId);

    /// <summary>True when <paramref name="userId"/> is a guest of <paramref name="wallId"/>.</summary>
    public static Task<bool> IsGuestAsync(BlocwerkDbContext db, Guid wallId, Guid userId, CancellationToken ct = default) =>
        GuestWalls(db, userId).AnyAsync(id => id == wallId, ct);

    /// <summary>
    /// Refuses a guest. For what <see cref="GuestWriteInterceptor"/> cannot see: bulk statements, files written before
    /// their row, and reads that hand out a way in (the invite and visitor links).
    /// </summary>
    /// <exception cref="GuestReadOnlyException">They are a guest of the wall.</exception>
    public static async Task EnsureNotGuestAsync(BlocwerkDbContext db, Guid wallId, Guid userId, CancellationToken ct = default)
    {
        if (await IsGuestAsync(db, wallId, userId, ct))
        {
            throw new GuestReadOnlyException();
        }
    }
}
