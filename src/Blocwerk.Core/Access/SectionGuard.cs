// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Access;

/// <summary>
/// Keeps a gym section (<see cref="WallKind.Section"/>) out of everything that is a wall's: joining, links, kiosk, keys,
/// runners, 3D, photos, resets, the public setting, leaving the gym. The owner of its row is the gym's owner, so a check
/// that asks for the wall's owner is not enough. <c>WallAdminGuard</c> asks here, and so do the few tools that check
/// the owner themselves.
/// </summary>
public static class SectionGuard
{
    /// <summary>The refusal every wall tool answers with.</summary>
    public const string Refusal = "This is a section of a gym, not a wall: it can't be joined, shared, scanned or connected to devices.";

    /// <summary>The walls among <paramref name="walls"/> that are walls: no gym section.</summary>
    /// <param name="walls">The walls to narrow, usually past the query filters.</param>
    /// <returns>The walls without the sections.</returns>
    public static IQueryable<Wall> OnlyBoards(this IQueryable<Wall> walls) => walls.Where(w => w.Kind == WallKind.Board);

    /// <summary>Throws <see cref="UnauthorizedAccessException"/> when <paramref name="wallId"/> is a section.</summary>
    /// <param name="db">Any context.</param>
    /// <param name="wallId">The wall.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>A task that completes when the wall is no section.</returns>
    public static async Task EnsureNotSectionAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct)
    {
        if (await db.Walls.IgnoreQueryFilters().AsNoTracking().AnyAsync(w => w.Id == wallId && w.Kind == WallKind.Section, ct))
        {
            throw new UnauthorizedAccessException(Refusal);
        }
    }

    /// <summary>The same for a wall that is loaded already.</summary>
    /// <param name="wall">The wall.</param>
    public static void EnsureNotSection(Wall wall)
    {
        if (wall.Kind == WallKind.Section)
        {
            throw new UnauthorizedAccessException(Refusal);
        }
    }
}
