// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Feed;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services;

/// <summary>
/// The one way a clip is deleted, whoever does it: the rows inside the caller's transaction, and all their files once that has
/// committed. A deletion that is taken back must not have cost the files, and one that stands must not leave any.
/// </summary>
internal static class BetaVideoDeletion
{
    /// <summary>
    /// Deletes the rows and says which files they named. The names are read under the rows' lock: the worker may be about to
    /// swap a file, and a name read before that would leave the new file behind.
    /// </summary>
    /// <param name="db">The context, inside a transaction.</param>
    /// <param name="target">The clips.</param>
    /// <param name="announce">Whether each gets its <c>video.deleted</c> row; not when the caller tells the walls otherwise.</param>
    /// <param name="logger">For the feed rows.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>What to hand to <see cref="DeleteFiles"/> after the commit, one per deleted clip.</returns>
    public static async Task<IReadOnlyList<BetaVideoFiles>> DeleteRowsAsync(
        BlocwerkDbContext db, IQueryable<BetaVideo> target, bool announce, ILogger logger, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Clips are deleted inside a transaction, so their files can go after its commit.");
        }

        var ids = await target.Select(v => v.Id).ToListAsync(ct);
        if (ids.Count == 0)
        {
            return [];
        }

        await FeedVideoBulk.LockAsync(db, ids, ct);
        var files = await target.Where(v => ids.Contains(v.Id)).Select(v => new BetaVideoFiles(v.Id, v.StoragePath)).ToListAsync(ct);
        var locked = files.Select(f => f.VideoId).ToList();
        IQueryable<BetaVideo> rows = target.Where(v => locked.Contains(v.Id));
        _ = announce ? await FeedVideoBulk.DeleteAsync(db, rows, logger, ct) : await rows.ExecuteDeleteAsync(ct);
        return files;
    }

    /// <summary>
    /// Deletes the files of clips whose rows are gone for good. Never throws: the deletion stands, and a file that cannot be
    /// removed is reported for cleaning up by hand.
    /// </summary>
    /// <param name="storage">The clip store.</param>
    /// <param name="clips">What <see cref="DeleteRowsAsync"/> returned.</param>
    /// <param name="logger">For what stayed.</param>
    public static void DeleteFiles(IBetaVideoStorage storage, IReadOnlyList<BetaVideoFiles> clips, ILogger logger)
    {
        foreach (var clip in clips)
        {
            Try(() => storage.Delete(clip.StoragePath), clip, logger);
            Try(() => storage.DeleteHlsDirectory(clip.VideoId), clip, logger);
        }
    }

    private static void Try(Action delete, BetaVideoFiles clip, ILogger logger)
    {
        try
        {
            delete();
        }
        catch (Exception ex)
        {
            logger.LogWarning(
                ex, "Beta clip {VideoId} is deleted, but not all its files ({StoragePath}); they need deleting by hand.", clip.VideoId, clip.StoragePath);
        }
    }
}
