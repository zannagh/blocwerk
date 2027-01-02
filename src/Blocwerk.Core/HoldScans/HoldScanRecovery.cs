// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Configuration;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.HoldScans;

/// <summary>
/// Looks at every folder in the store: brings back rows a restored database lacks, removes restored files of what was
/// deleted, and puts records right that name an earlier owner. Does nothing while hold scans are off. A folder without
/// a row is removed only where a row says its scan was deleted or its account erased.
/// </summary>
public sealed class HoldScanRecovery(
    RootDbContextFactory dbContextFactory,
    IHoldScanStore store,
    HoldScanFolders folders,
    BlocwerkSettings settings,
    ILogger<HoldScanRecovery> logger)
{
    /// <summary>Looks at every folder once.</summary>
    /// <returns>How many rows were brought back, broken ones included.</returns>
    public async Task<int> RunAsync(CancellationToken ct)
    {
        var restored = 0;
        if (!settings.HoldScans.Enabled)
        {
            return restored;
        }

        foreach (var folder in await store.ListAsync(ct))
        {
            try
            {
                restored += await LookAtAsync(folder, ct) ? 1 : 0;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or DbUpdateException)
            {
                logger.LogWarning(ex, "Hold scan folder {Folder} could not be looked at", folder);
            }
        }

        return restored;
    }

    private async Task<bool> LookAtAsync(Guid folder, CancellationToken ct)
    {
        await using var db = dbContextFactory.CreateDbContext();
        var owner = await db.HoldScans.AsNoTracking().FirstOrDefaultAsync(s => s.Folder == folder, ct);
        if (owner is not null)
        {
            await HoldScanRecords.RepairAsync(store, folders, owner, ct);
            return false;
        }

        if (await HoldScanRecords.ReadAsync(store, folder, ct) is not { } record)
        {
            logger.LogWarning("Hold scan folder {Folder} has no row and no record that can be read; it stays", folder);
            return false;
        }

        var user = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == record.UserId, ct);
        var row = await db.HoldScans.AsNoTracking()
            .FirstOrDefaultAsync(s => s.UserId == record.UserId && s.Id == record.ScanId, ct);
        if (user?.DeletedAt is not null || row?.Status == HoldScanStatus.Deleted)
        {
            await folders.RemoveAsync(folder, ct);
            return false;
        }

        if (user is null || row is not null)
        {
            logger.LogWarning("Hold scan folder {Folder} has no row and no proof that it was deleted; it stays", folder);
            return false;
        }

        db.HoldScans.Add(await RowOfAsync(folder, record, ct));
        await db.SaveChangesAsync(ct);
        return true;
    }

    /// <summary>Complete only when every file matches the record; otherwise broken, with nothing removed.</summary>
    private async Task<HoldScan> RowOfAsync(Guid folder, HoldScanRecord record, CancellationToken ct)
    {
        var scan = new HoldScan
        {
            UserId = record.UserId,
            Id = record.ScanId,
            Folder = folder,
            Name = record.Name,
            Way = record.Way,
            CreatedAt = record.CreatedAt,
            Store = store.Kind,
        };
        if (!await HoldScanVerifier.MatchesAsync(store, folder, record, ct))
        {
            scan.Status = HoldScanStatus.Broken;
            scan.Bytes = await StoredBytesAsync(folder, ct);
            logger.LogWarning("Hold scan folder {Folder}: files are missing or not what the record says; kept as broken", folder);
            return scan;
        }

        scan.Status = HoldScanStatus.Complete;
        scan.CompletedAt = record.CompletedAt;
        scan.Bytes = record.Bytes;
        scan.Sha256 = record.HashOf(HoldScanFile.Scan);
        scan.ModelSha256 = record.HashOf(HoldScanFile.ModelUsdz);
        scan.PreviewSha256 = record.HashOf(HoldScanFile.Preview);
        logger.LogInformation("Hold scan folder {Folder} had no row; it is back", folder);
        return scan;
    }

    private async Task<long> StoredBytesAsync(Guid folder, CancellationToken ct)
    {
        var total = 0L;
        foreach (var file in new[] { HoldScanFile.Scan, HoldScanFile.ModelUsdz, HoldScanFile.ModelGlb, HoldScanFile.Preview })
        {
            total += await store.SizeAsync(folder, file, ct) ?? 0;
        }

        return total;
    }
}
