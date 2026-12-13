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
public static class WallVersionLock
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

    /// <summary>
    /// Saves a change that writes boulders AND the wall row (a wall update, the hold-move re-measure) with the wall row
    /// locked first. A boulder save holds the row shared and then writes its boulder; writing the boulders first and the
    /// wall row last would wait for that save while it waits for ours: a deadlock. Already in a transaction, it only saves.
    /// </summary>
    public static async Task SaveWallFirstAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct = default)
    {
        if (!db.Database.IsNpgsql() || db.Database.CurrentTransaction is not null)
        {
            await db.SaveChangesAsync(ct);
            return;
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await TakeAsync(db, wallId, ct);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
    }

    /// <summary>
    /// As <see cref="TakeAsync"/> for the wall of a geometry model, inside the caller's open transaction: a swap of the
    /// model's texture or view rows takes it before it decides which old files no row names, as a demo copy of the wall
    /// takes it before it reads those rows to copy them.
    /// </summary>
    public static async Task TakeForModelAsync(BlocwerkDbContext db, Guid modelId, CancellationToken ct)
    {
        if (!db.Database.IsNpgsql())
        {
            return;
        }

        var wallId = await db.WallGeometryModels.IgnoreQueryFilters().Where(m => m.Id == modelId)
            .Select(m => (Guid?)m.WallId).FirstOrDefaultAsync(ct);
        if (wallId is { } id)
        {
            await TakeAsync(db, id, ct);
        }
    }

    /// <summary>Takes the wall for an undo inside its open transaction: waits for running saves and keeps new ones out.</summary>
    public static Task TakeAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct) =>
        db.Database.IsNpgsql()
            ? db.Database.ExecuteSqlRawAsync("SELECT 1 FROM \"Walls\" WHERE \"Id\" = {0} FOR UPDATE", [wallId], ct)
            : Task.CompletedTask;
}
