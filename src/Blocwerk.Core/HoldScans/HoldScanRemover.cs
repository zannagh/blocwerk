// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.HoldScans;

/// <summary>
/// Removes the files of scans their rows have already given up, and keeps records in step with rows. Never throws for a
/// file it cannot reach: what is left is tried again by the next upkeep.
/// </summary>
public sealed class HoldScanRemover(RootDbContextFactory dbContextFactory, IHoldScanStore store, ILogger<HoldScanRemover> logger)
{
    /// <summary>Removes the files of deleted scans, of one person or of all, and the rows of erased accounts.</summary>
    public async Task FinishAsync(Guid? userId, CancellationToken ct)
    {
        await using var db = dbContextFactory.CreateDbContext();
        var pending = await db.HoldScans.AsNoTracking()
            .Where(s => s.Status == HoldScanStatus.Deleted && s.Folder != null && (userId == null || s.UserId == userId))
            .Select(s => new { s.UserId, s.Id, Folder = s.Folder!.Value })
            .ToListAsync(ct);
        foreach (var scan in pending)
        {
            if (await TryDeleteAsync(scan.Folder, ct))
            {
                await db.HoldScans.Where(s => s.UserId == scan.UserId && s.Id == scan.Id)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.Folder, (Guid?)null), ct);
            }
        }

        // An erased account's phones cannot send anything again, so not even the ids are kept.
        await db.HoldScans
            .Where(s => s.Status == HoldScanStatus.Deleted && s.Folder == null && (userId == null || s.UserId == userId)
                && db.Users.Any(u => u.Id == s.UserId && u.DeletedAt != null))
            .ExecuteDeleteAsync(ct);
    }

    /// <summary>Removes folders no row names any more.</summary>
    public async Task DropFoldersAsync(IReadOnlyCollection<Guid> folders, CancellationToken ct)
    {
        foreach (var folder in folders)
        {
            await TryDeleteAsync(folder, ct);
        }
    }

    /// <summary>Writes the records of one person's complete scans anew.</summary>
    public async Task RewriteRecordsAsync(Guid userId, CancellationToken ct)
    {
        await using var db = dbContextFactory.CreateDbContext();
        var scans = await db.HoldScans.AsNoTracking()
            .Where(s => s.UserId == userId && s.Status == HoldScanStatus.Complete && s.Folder != null)
            .ToListAsync(ct);
        foreach (var scan in scans)
        {
            try
            {
                await HoldScanRecords.WriteAsync(store, scan, ct);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                logger.LogWarning(ex, "The record of hold scan folder {Folder} was not rewritten", scan.Folder);
            }
        }
    }

    private async Task<bool> TryDeleteAsync(Guid folder, CancellationToken ct)
    {
        try
        {
            await store.DeleteAsync(folder, ct);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Hold scan folder {Folder} was not removed", folder);
            return false;
        }
    }
}
