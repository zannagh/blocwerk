// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Access;

/// <summary>
/// The one rule that carries a gym role onto the gym's walls: a gym admin is an admin of each of its walls, a gym
/// moderator a moderator, with no member row on the wall. A home wall (no gym) gives and takes nothing here, and a role
/// on a wall never reaches the gym. A gym's section is no wall: there <see cref="GymClimberAccess"/> decides.
/// </summary>
public static class GymWallAccess
{
    /// <summary>The role <paramref name="userId"/> holds in the gym of <paramref name="wallId"/>, or null (also for a home wall).</summary>
    /// <param name="db">Any context; the filters are ignored, as the owner check of <c>WallAdminGuard</c> ignores them.</param>
    /// <param name="wallId">The wall.</param>
    /// <param name="userId">The person.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The gym role, or null.</returns>
    public static Task<GymRole?> RoleAsync(BlocwerkDbContext db, Guid wallId, Guid userId, CancellationToken ct = default) =>
        db.GymMembers.IgnoreQueryFilters().AsNoTracking()
            .Where(m => m.UserId == userId && db.Walls.IgnoreQueryFilters().Any(w => w.Id == wallId && w.GymId == m.GymId && w.Kind == WallKind.Board))
            .Select(m => (GymRole?)m.Role)
            .FirstOrDefaultAsync(ct);

    /// <summary>The walls <paramref name="userId"/> is an admin of through a gym.</summary>
    /// <param name="db">Any context; the filters are ignored.</param>
    /// <param name="userId">The person.</param>
    /// <returns>The walls' ids, as a query.</returns>
    public static IQueryable<Guid> AdministeredWalls(BlocwerkDbContext db, Guid userId) =>
        db.Walls.IgnoreQueryFilters().AsNoTracking().OnlyBoards()
            .Where(w => db.GymMembers.IgnoreQueryFilters().Any(m => m.UserId == userId && m.Role == GymRole.Admin && m.GymId == w.GymId))
            .Select(w => w.Id);

    /// <summary>Whether both people are on one wall, each as its member or through its gym; false where neither has a gym role.</summary>
    /// <param name="db">Any context; the filters are ignored, so the caller decides about hidden accounts first.</param>
    /// <param name="userA">One person.</param>
    /// <param name="userB">The other.</param>
    /// <returns>Whether there is such a wall.</returns>
    public static Task<bool> ShareAWallAsync(BlocwerkDbContext db, Guid userA, Guid userB) =>
        db.Walls.IgnoreQueryFilters().OnlyBoards().Where(w => w.GymId != null).AnyAsync(w =>
            (w.Members.Any(m => m.UserId == userA) || db.GymMembers.Any(m => m.GymId == w.GymId && m.UserId == userA))
            && (w.Members.Any(m => m.UserId == userB) || db.GymMembers.Any(m => m.GymId == w.GymId && m.UserId == userB)));

    /// <summary>The wall role a person acts with: the higher of their own member row and what their gym role gives.</summary>
    /// <param name="wallRole">Their role as a member of the wall, or null.</param>
    /// <param name="gymRole">Their role in the wall's gym, or null.</param>
    /// <returns>The role to decide by, or null when they hold neither.</returns>
    public static WallRole? Effective(WallRole? wallRole, GymRole? gymRole) => gymRole switch
    {
        GymRole.Admin => WallRole.Admin,
        GymRole.Moderator when wallRole != WallRole.Admin => WallRole.Moderator,
        _ => wallRole,
    };
}
