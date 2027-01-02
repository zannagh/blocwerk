// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.HoldScans;

/// <summary>
/// Brings back rows a restored database lacks, from the records in the store. Never removes a file that has no row.
/// </summary>
public sealed class HoldScanRecovery(RootDbContextFactory dbContextFactory, IHoldScanStore store, ILogger<HoldScanRecovery> logger)
{
    /// <summary>Looks at every folder once.</summary>
    /// <returns>How many rows were brought back.</returns>
    public async Task<int> RunAsync(CancellationToken ct)
    {
        var restored = 0;
        foreach (var folder in await store.ListAsync(ct))
        {
            try
            {
                restored += await RestoreAsync(folder, ct) ? 1 : 0;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or DbUpdateException)
            {
                logger.LogWarning(ex, "Hold scan folder {Folder} could not be looked at", folder);
            }
        }

        return restored;
    }

    private async Task<bool> RestoreAsync(Guid folder, CancellationToken ct)
    {
        await using var db = dbContextFactory.CreateDbContext();
        if (await db.HoldScans.AnyAsync(s => s.Folder == folder, ct)
            || await HoldScanRecords.ReadAsync(store, folder, ct) is not { } record
            || await db.HoldScans.AnyAsync(s => s.UserId == record.UserId && s.Id == record.ScanId, ct)
            || !await db.Users.AnyAsync(u => u.Id == record.UserId && u.DeletedAt == null, ct)
            || await store.SizeAsync(folder, HoldScanFile.Scan, ct) is null)
        {
            return false;
        }

        db.HoldScans.Add(RowOf(folder, record));
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Hold scan folder {Folder} had no row; it is back", folder);
        return true;
    }

    private HoldScan RowOf(Guid folder, HoldScanRecord record) => new()
    {
        UserId = record.UserId,
        Id = record.ScanId,
        Folder = folder,
        Name = record.Name,
        Way = record.Way,
        CreatedAt = record.CreatedAt,
        CompletedAt = record.CompletedAt,
        Status = HoldScanStatus.Complete,
        Store = store.Kind,
        Bytes = record.Bytes,
        Sha256 = Convert.FromHexString(record.Sha256),
        ModelSha256 = record.ModelSha256 is { } model ? Convert.FromHexString(model) : null,
        PreviewSha256 = record.PreviewSha256 is { } preview ? Convert.FromHexString(preview) : null,
    };
}
