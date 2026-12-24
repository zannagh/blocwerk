// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services;

/// <summary>
/// Files in the clip store that no clip refers to. A clip can be deleted, also with its uploader's account, while a new file
/// for it is being made; what was made is then dropped with it.
/// </summary>
internal static class BetaVideoLeftovers
{
    /// <summary>Older than any upload or conversion that could still be about to name its file in a row.</summary>
    public static readonly TimeSpan MinAge = TimeSpan.FromDays(1);

    /// <summary>
    /// After a write that changed no row, or did not say whether it did: deletes <paramref name="storedName"/> unless the clip
    /// names it, and the clip's HLS ladder when the clip is gone. Asks the row, so a file it does name is never lost; when the
    /// row cannot be asked, everything stays.
    /// </summary>
    /// <param name="contexts">The clips.</param>
    /// <param name="storage">The clip store.</param>
    /// <param name="videoId">The clip.</param>
    /// <param name="storedName">The file just made for it, or null when only the ladder is in question.</param>
    /// <param name="logger">For what could not be deleted.</param>
    /// <returns>Whether the clip is gone.</returns>
    public static async Task<bool> DropUnnamedAsync(
        RootDbContextFactory contexts, IBetaVideoStorage storage, Guid videoId, string? storedName, ILogger logger)
    {
        try
        {
            await using var db = contexts.CreateUnfilteredDbContext();
            var clip = await db.BetaVideos.AsNoTracking().Where(v => v.Id == videoId).Select(v => new { v.StoragePath }).FirstOrDefaultAsync();
            if (clip?.StoragePath != storedName)
            {
                storage.Delete(storedName);
            }

            if (clip is not null)
            {
                return false;
            }

            storage.DeleteHlsDirectory(videoId);
            logger.LogInformation("Beta clip {VideoId} was deleted meanwhile; the files made for it are gone too.", videoId);
            return true;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not look after the files of beta clip {VideoId}; one may be left behind.", videoId);
            return false;
        }
    }

    /// <summary>Counts the files and ladders in the store that no clip refers to and that are at least a day old. Deletes nothing.</summary>
    /// <param name="contexts">The clips.</param>
    /// <param name="storage">The clip store.</param>
    /// <param name="now">The current time.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>How many there are.</returns>
    public static async Task<int> CountAsync(RootDbContextFactory contexts, IBetaVideoStorage storage, DateTimeOffset now, CancellationToken ct)
    {
        // The store first, the rows after it: whatever was named in between counts as named.
        var (files, ladders) = storage.StoredBefore(now - MinAge);
        if (files.Count + ladders.Count == 0)
        {
            return 0;
        }

        await using var db = contexts.CreateUnfilteredDbContext();
        var rows = await db.BetaVideos.AsNoTracking().Select(v => new { v.Id, v.StoragePath, v.HasHls }).ToListAsync(ct);
        var named = rows.Select(r => r.StoragePath).ToHashSet();
        var streamed = rows.Where(r => r.HasHls).Select(r => r.Id).ToHashSet();
        return files.Count(f => !named.Contains(f)) + ladders.Count(l => !streamed.Contains(l));
    }
}
