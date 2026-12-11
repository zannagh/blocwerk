// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Access;

/// <summary>
/// Keeps the demo wall (<see cref="Entities.Wall.IsDemo"/>) closed: nobody becomes a member (no invite link is made,
/// rotated or redeemed), nobody gets in through a visitor link, no kiosk tablet is paired with it, no wall API key is
/// made for it and no 3D runner serves it. With no member and an owner nobody signs in as, nothing but the app admin's
/// refresh writes to it; anyone else reads it through its share token, as any share link is read.
/// </summary>
public static class DemoWallGuard
{
    /// <summary>The refusal every closed action answers with.</summary>
    public const string Refusal = "This is the demo wall: it can't be joined, shared or connected to devices.";

    /// <summary>True when <paramref name="wallId"/> is the demo wall, past the membership filter.</summary>
    /// <param name="db">Any context.</param>
    /// <param name="wallId">The wall.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>Whether the wall is a demo wall.</returns>
    public static Task<bool> IsDemoAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct) =>
        db.Walls.IgnoreQueryFilters().AsNoTracking().AnyAsync(w => w.Id == wallId && w.IsDemo, ct);

    /// <summary>Throws <see cref="UnauthorizedAccessException"/> when <paramref name="wallId"/> is the demo wall.</summary>
    /// <param name="db">Any context.</param>
    /// <param name="wallId">The wall.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>A task that completes when the wall is not a demo wall.</returns>
    public static async Task EnsureNotDemoAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct)
    {
        if (await IsDemoAsync(db, wallId, ct))
        {
            throw new UnauthorizedAccessException(Refusal);
        }
    }
}
