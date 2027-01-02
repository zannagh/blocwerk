// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.HoldScans;

/// <summary>
/// Finishes the deletions the rows have on record. Runs whether hold scans are on or not. A file it cannot reach is
/// tried again by the next upkeep.
/// </summary>
public sealed class HoldScanRemover(
    RootDbContextFactory dbContextFactory, HoldScanFolders folders, IHoldScanStore store, ILogger<HoldScanRemover> logger)
{
    /// <summary>Removes the files of deleted scans, of one person or of all, and the rows of erased accounts.</summary>
    public async Task FinishAsync(Guid? userId, CancellationToken ct)
    {
        await using var db = dbContextFactory.CreateDbContext();
        var erased = db.Users.Where(u => u.DeletedAt != null).Select(u => u.Id);

        // Put in while the erasure ran: given up like the rest.
        await HoldScanRows.MarkDeletedAsync(
            db.HoldScans.Where(s => s.Status != HoldScanStatus.Deleted && erased.Contains(s.UserId)
                && (userId == null || s.UserId == userId)),
            ct);
        var pending = await db.HoldScans.AsNoTracking()
            .Where(s => s.Status == HoldScanStatus.Deleted && s.Folder != null && (userId == null || s.UserId == userId))
            .Select(s => new { s.UserId, s.Id, Folder = s.Folder!.Value })
            .ToListAsync(ct);
        foreach (var scan in pending)
        {
            if (await TryRemoveAsync(scan.Folder, ct))
            {
                // Only the deletion just finished: a scan sent again meanwhile has a folder of its own.
                await db.HoldScans
                    .Where(s => s.UserId == scan.UserId && s.Id == scan.Id && s.Status == HoldScanStatus.Deleted
                        && s.Folder == scan.Folder)
                    .ExecuteUpdateAsync(s => s.SetProperty(x => x.Folder, (Guid?)null), ct);
            }
        }

        // An erased account's phones cannot send anything again, so not even the ids are kept.
        await db.HoldScans
            .Where(s => s.Status == HoldScanStatus.Deleted && s.Folder == null && erased.Contains(s.UserId)
                && (userId == null || s.UserId == userId))
            .ExecuteDeleteAsync(ct);
    }

    /// <summary>Puts the records of one person's complete scans right; the upkeep does what fails here.</summary>
    public async Task RewriteRecordsAsync(Guid userId, CancellationToken ct)
    {
        await using var db = dbContextFactory.CreateDbContext();
        var scans = await db.HoldScans.AsNoTracking()
            .Where(s => s.UserId == userId && s.Status == HoldScanStatus.Complete)
            .ToListAsync(ct);
        foreach (var scan in scans)
        {
            await HoldScanRecords.RepairAsync(store, folders, scan, ct);
        }
    }

    private async Task<bool> TryRemoveAsync(Guid folder, CancellationToken ct)
    {
        try
        {
            await folders.RemoveAsync(folder, ct);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Hold scan folder {Folder} was not removed", folder);
            return false;
        }
    }
}
