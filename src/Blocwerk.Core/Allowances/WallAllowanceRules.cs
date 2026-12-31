// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Allowances;

/// <summary>How many home walls an account has and may have. App admins have no limit; callers decide that first.</summary>
internal static class WallAllowanceRules
{
    /// <summary>The home walls the person owns: a gym's walls and the demo wall do not count.</summary>
    public static Task<int> OwnedAsync(BlocwerkDbContext db, Guid userId, CancellationToken ct) =>
        db.Walls.IgnoreQueryFilters().OnlyBoards().CountAsync(w => w.OwnerId == userId && w.GymId == null && !w.IsDemo, ct);

    /// <summary>As <see cref="OwnedAsync"/> for several people at once; who owns none is left out.</summary>
    public static Task<Dictionary<Guid, int>> OwnedByAsync(BlocwerkDbContext db, IReadOnlyCollection<Guid> userIds, CancellationToken ct) =>
        db.Walls.IgnoreQueryFilters().OnlyBoards().Where(w => userIds.Contains(w.OwnerId) && w.GymId == null && !w.IsDemo)
            .GroupBy(w => w.OwnerId)
            .Select(g => new { g.Key, Count = g.Count() })
            .ToDictionaryAsync(g => g.Key, g => g.Count, ct);

    /// <summary>The walls the person owns inside gyms; the gyms' sections are no walls.</summary>
    public static Task<int> InGymsAsync(BlocwerkDbContext db, Guid userId, CancellationToken ct) =>
        db.Walls.IgnoreQueryFilters().OnlyBoards().CountAsync(w => w.OwnerId == userId && w.GymId != null && !w.IsDemo, ct);

    /// <summary>The instance's limit, or more where an app admin approved more.</summary>
    public static async Task<int> AllowedAsync(BlocwerkDbContext db, Guid userId, int cap, CancellationToken ct) =>
        Math.Max(
            cap,
            await db.WallRequests.IgnoreQueryFilters()
                .Where(r => r.UserId == userId && r.Status == WallRequestStatus.Approved)
                .MaxAsync(r => r.AllowedWalls, ct) ?? 0);
}
