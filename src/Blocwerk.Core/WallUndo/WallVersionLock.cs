// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Blocwerk.Core.WallUndo;

/// <summary>
/// The wall row as the lock between saving a boulder and undoing an update. Boulder saves share it, so they never wait for
/// each other; an undo takes it alone. A save that had to wait then checks its holds against the wall that came back. The
/// row lock also works across servers, and an update's confirm takes part because it writes the wall row. SQLite (the
/// tests) has no row locks and one writer at a time.
/// </summary>
internal static class WallVersionLock
{
    /// <summary>Opens a transaction that holds the wall's version still; null on SQLite. Commit it after the save.</summary>
    public static async Task<IDbContextTransaction?> ShareAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct = default)
    {
        if (!db.Database.IsNpgsql())
        {
            return null;
        }

        var transaction = await db.Database.BeginTransactionAsync(ct);
        await db.Database.ExecuteSqlRawAsync("SELECT 1 FROM \"Walls\" WHERE \"Id\" = {0} FOR SHARE", [wallId], ct);
        return transaction;
    }

    /// <summary>As <see cref="ShareAsync"/> for the wall of a boulder.</summary>
    public static async Task<IDbContextTransaction?> ShareForBoulderAsync(BlocwerkDbContext db, Guid boulderId)
    {
        var wallId = await db.Boulders.Where(b => b.Id == boulderId).Select(b => (Guid?)b.WallId).FirstOrDefaultAsync();
        return wallId is { } id ? await ShareAsync(db, id) : null;
    }

    /// <summary>Takes the wall for an undo inside its open transaction: waits for running saves and keeps new ones out.</summary>
    public static Task TakeAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct) =>
        db.Database.IsNpgsql()
            ? db.Database.ExecuteSqlRawAsync("SELECT 1 FROM \"Walls\" WHERE \"Id\" = {0} FOR UPDATE", [wallId], ct)
            : Task.CompletedTask;
}
