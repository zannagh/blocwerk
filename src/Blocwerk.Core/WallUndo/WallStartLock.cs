// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Blocwerk.Core.WallUndo;

/// <summary>
/// For saving what starts a scan or an update: the wall is taken (<see cref="WallVersionLock"/>) before the save, so a change
/// of the 3D model either sees the start, or the start sees the changed model.
/// </summary>
internal static class WallStartLock
{
    /// <summary>A transaction that holds the wall; commit it after the save.</summary>
    public static async Task<IDbContextTransaction> HoldAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct = default)
    {
        var transaction = await db.Database.BeginTransactionAsync(ct);
        await WallVersionLock.TakeAsync(db, wallId, ct);
        return transaction;
    }

    /// <summary>Whether the wall's active model is still <paramref name="read"/> (null: it still has none).</summary>
    public static async Task<bool> StillActiveAsync(BlocwerkDbContext db, Guid wallId, Guid? read, CancellationToken ct = default) =>
        await db.WallGeometryModels.Where(m => m.WallId == wallId && m.IsActive).Select(m => (Guid?)m.Id).FirstOrDefaultAsync(ct) == read;
}
