// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Access;

/// <summary>
/// The one reader of <see cref="Wall.IsPublic"/> (besides the wall query filter of a <see cref="BlocwerkDbContext.PublicOnly"/>
/// context). A page or service that wants to know whether a wall is public asks here; a test fails when
/// <c>.IsPublic</c> is read or written anywhere else. Only the wall's owner makes a wall public (<c>PublicWallService</c>).
/// </summary>
public static class PublicWalls
{
    /// <summary>The public walls among <paramref name="walls"/>.</summary>
    /// <param name="walls">The walls to narrow.</param>
    /// <returns>The walls whose flag is set.</returns>
    public static IQueryable<Wall> OnlyPublic(this IQueryable<Wall> walls) => walls.Where(w => w.IsPublic);

    /// <summary>Whether <paramref name="wall"/> carries the flag (the stored value, whatever the instance switch says).</summary>
    /// <param name="wall">A loaded wall.</param>
    /// <returns>The stored flag.</returns>
    internal static bool IsFlagged(Wall wall) => wall.IsPublic;

    /// <summary>
    /// Sets the flag on a loaded wall. The one writer: <c>PublicWallService</c> calls it after its owner, switch, demo and
    /// checklist checks, and nothing else does.
    /// </summary>
    /// <param name="wall">A tracked wall.</param>
    /// <param name="isPublic">The new value.</param>
    internal static void Flag(Wall wall, bool isPublic) => wall.IsPublic = isPublic;

    /// <summary>
    /// Makes <paramref name="wallId"/> private in one statement, when its owner changes without the new owner's doing
    /// (the old owner's account was deleted): the checklist was the old owner's, so the new one starts from a private wall.
    /// </summary>
    /// <param name="db">Any context; the membership filter is ignored.</param>
    /// <param name="wallId">The wall that changed hands.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>True when the wall was public.</returns>
    internal static async Task<bool> ClearOnHandoverAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct) =>
        await db.Walls.IgnoreQueryFilters().Where(w => w.Id == wallId && w.IsPublic)
            .ExecuteUpdateAsync(s => s.SetProperty(w => w.IsPublic, false), ct) > 0;

    /// <summary>
    /// The read grant for <paramref name="wallId"/> on a public-only context: <see cref="WallReadGrantKind.Public"/> when the
    /// wall is public, otherwise a refusal. A context that is not stamped <see cref="BlocwerkDbContext.PublicOnly"/> never
    /// gets one, so the grant cannot be had by accident.
    /// </summary>
    /// <param name="db">A context from <c>PublicOnlyDbContextFactory</c>.</param>
    /// <param name="wallId">The wall asked for.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The grant or a refusal; the same refusal for a wall that is missing and one that is private.</returns>
    public static async Task<WallReadGrant> GrantAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct = default)
    {
        if (!db.PublicOnly)
        {
            return WallReadGrant.Denied(wallId);
        }

        return await db.Walls.OnlyPublic().AnyAsync(w => w.Id == wallId, ct)
            ? new WallReadGrant(WallReadGrantKind.Public, wallId)
            : WallReadGrant.Denied(wallId);
    }
}
