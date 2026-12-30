// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.WallUndo;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services;

/// <summary>
/// The clips of boulders that are deleted, alone or with their wall. The database would drop the rows by itself, but nobody
/// would know their files any more. Nothing brings such a clip back, also not where the boulder itself can be reverted: the
/// change journal does not record clips. So the files go as soon as the deletion has committed.
/// </summary>
internal static class ClipsOfDeletedBoulders
{
    /// <summary>
    /// Saves <paramref name="db"/>, in which boulders or walls were removed, in a transaction of its own, and then deletes the
    /// files of their clips. A save that fails keeps every file; a file that cannot be deleted is logged and fails nothing.
    /// </summary>
    /// <param name="db">The context, not in a transaction.</param>
    /// <param name="storage">The clip store.</param>
    /// <param name="logger">For what stayed.</param>
    /// <param name="first">Run in the same transaction, before anything else.</param>
    /// <returns>A task.</returns>
    public static async Task SaveAsync(BlocwerkDbContext db, IBetaVideoStorage? storage, ILogger logger, Func<Task>? first = null)
    {
        IReadOnlyList<BetaVideoFiles> clips;
        await using (var transaction = await db.Database.BeginTransactionAsync())
        {
            if (first is not null)
            {
                await first();
            }

            clips = await DeleteRowsOfRemovedAsync(db, logger, CancellationToken.None);
            await db.SaveChangesAsync();
            await transaction.CommitAsync();
        }

        DeleteFiles(storage, clips, logger);
    }

    /// <summary>Deletes the clips of every boulder and wall the context is about to delete, before its save.</summary>
    /// <param name="db">The context, inside a transaction.</param>
    /// <param name="logger">For the deletion.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>What to hand to <see cref="DeleteFiles"/> after the commit.</returns>
    public static async Task<IReadOnlyList<BetaVideoFiles>> DeleteRowsOfRemovedAsync(BlocwerkDbContext db, ILogger logger, CancellationToken ct)
    {
        var walls = db.ChangeTracker.Entries<Wall>().Where(e => e.State == EntityState.Deleted).Select(e => e.Entity.Id).Order().ToList();
        var boulders = db.ChangeTracker.Entries<Boulder>().Where(e => e.State == EntityState.Deleted).Select(e => e.Entity.Id).ToList();
        if (walls.Count + boulders.Count == 0)
        {
            return [];
        }

        // The wall before its boulders, as everywhere; it also keeps new boulders out.
        foreach (var wall in walls)
        {
            await WallVersionLock.TakeAsync(db, wall, ct);
        }

        var clips = await DeleteRowsAsync(db, db.Boulders.Where(b => boulders.Contains(b.Id) || walls.Contains(b.WallId)), logger, ct);
        var gone = clips.Select(c => c.VideoId).ToHashSet();
        foreach (var row in db.ChangeTracker.Entries<BetaVideo>().Where(e => gone.Contains(e.Entity.Id)).ToList())
        {
            row.State = EntityState.Detached; // Loaded with its boulder: the save would look for the row and fail.
        }

        return clips;
    }

    /// <summary>
    /// Deletes the clips of <paramref name="target"/>, which the caller deletes in the same transaction. The boulders are
    /// locked first: an upload that is about to finish waits, finds its boulder gone and takes its own file back.
    /// </summary>
    /// <param name="db">The context, inside a transaction.</param>
    /// <param name="target">The boulders.</param>
    /// <param name="logger">For the deletion.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>What to hand to <see cref="DeleteFiles"/> after the commit.</returns>
    public static async Task<IReadOnlyList<BetaVideoFiles>> DeleteRowsAsync(
        BlocwerkDbContext db, IQueryable<Boulder> target, ILogger logger, CancellationToken ct)
    {
        var ids = await target.IgnoreQueryFilters().Select(b => b.Id).ToListAsync(ct);
        if (ids.Count > 0 && db.Database.IsNpgsql())
        {
            await db.Database.ExecuteSqlRawAsync(
                "SELECT 1 FROM \"Boulders\" WHERE \"Id\" = ANY({0}) ORDER BY \"Id\" FOR UPDATE", [ids.ToArray()], ct);
        }

        // Hidden and blocked people's clips too. No feed row per clip: the boulder's or the wall's says it.
        var clips = db.BetaVideos.IgnoreQueryFilters().Where(v => ids.Contains(v.BoulderId));
        return await BetaVideoDeletion.DeleteRowsAsync(db, clips, announce: false, logger, ct);
    }

    /// <summary>Deletes the files after the commit; never throws. A host without a clip store reports them instead.</summary>
    /// <param name="storage">The clip store.</param>
    /// <param name="clips">What the deletion returned.</param>
    /// <param name="logger">For what stayed.</param>
    public static void DeleteFiles(IBetaVideoStorage? storage, IReadOnlyList<BetaVideoFiles> clips, ILogger logger)
    {
        if (storage is not null)
        {
            BetaVideoDeletion.DeleteFiles(storage, clips, logger);
        }
        else if (clips.Count > 0)
        {
            logger.LogWarning("The files of {Count} deleted beta clip(s) stay: this host has no clip store.", clips.Count);
        }
    }
}
