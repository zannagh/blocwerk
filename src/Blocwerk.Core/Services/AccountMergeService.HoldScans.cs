// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services;

/// <summary>Hold scans when two accounts become one.</summary>
public partial class AccountMergeService
{
    /// <summary>
    /// The source's scans follow. Where both have the same scan, the one further along stays (complete, then uploading,
    /// then deleted), the target's where they are level. The larger allowance stays.
    /// </summary>
    /// <returns>The folders of the rows dropped, to remove after the commit.</returns>
    private static async Task<IReadOnlyCollection<Guid>> MoveHoldScansAsync(BlocwerkDbContext db, Guid sourceUserId, Guid targetUserId)
    {
        var dropped = new List<Guid>();
        var both = await db.HoldScans.AsNoTracking()
            .Where(s => s.UserId == sourceUserId && db.HoldScans.Any(t => t.UserId == targetUserId && t.Id == s.Id))
            .ToListAsync();
        foreach (var source in both)
        {
            var target = await db.HoldScans.AsNoTracking().SingleAsync(t => t.UserId == targetUserId && t.Id == source.Id);
            var loser = Rank(source) > Rank(target) ? target : source;
            await db.HoldScans.Where(s => s.UserId == loser.UserId && s.Id == loser.Id).ExecuteDeleteAsync();
            if (loser.Folder is { } folder)
            {
                dropped.Add(folder);
            }
        }

        await db.HoldScans.Where(s => s.UserId == sourceUserId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.UserId, targetUserId));
        await MoveHoldScanAllowanceAsync(db, sourceUserId, targetUserId);
        return dropped;
    }

    private static int Rank(HoldScan scan) => scan.Status switch
    {
        HoldScanStatus.Complete => 2,
        HoldScanStatus.Uploading => 1,
        _ => 0,
    };

    private static async Task MoveHoldScanAllowanceAsync(BlocwerkDbContext db, Guid sourceUserId, Guid targetUserId)
    {
        var source = await db.HoldScanAllowances.AsNoTracking().FirstOrDefaultAsync(a => a.UserId == sourceUserId);
        if (source is null)
        {
            return;
        }

        await db.HoldScanAllowances.Where(a => a.UserId == sourceUserId).ExecuteDeleteAsync();
        var raised = await db.HoldScanAllowances.Where(a => a.UserId == targetUserId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Bytes, x => x.Bytes > source.Bytes ? x.Bytes : source.Bytes));
        if (raised == 0)
        {
            db.HoldScanAllowances.Add(new HoldScanAllowance { UserId = targetUserId, Bytes = source.Bytes });
            await db.SaveChangesAsync();
        }
    }

    /// <summary>After the commit: the records name the new owner, and the dropped rows' files go.</summary>
    private async Task SettleHoldScanFilesAsync(Guid targetUserId, IReadOnlyCollection<Guid> dropped)
    {
        if (holdScans is not null)
        {
            await holdScans.DropFoldersAsync(dropped, CancellationToken.None);
            await holdScans.RewriteRecordsAsync(targetUserId, CancellationToken.None);
        }
    }
}
