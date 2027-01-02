// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.HoldScans;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services;

/// <summary>Hold scans when two accounts become one.</summary>
public partial class AccountMergeService
{
    /// <summary>
    /// The source's scans follow. Where both have the same scan, one stays: complete before uploading before broken
    /// before deleted, of two complete ones the later, else the target's. So a complete copy on one account outlives a
    /// deletion on the other, on purpose. The one given up moves to the kept account as deleted under an id of its own,
    /// so that its files are on record with the commit and the upkeep removes them whatever happens next. The larger
    /// allowance stays.
    /// </summary>
    private static async Task MoveHoldScansAsync(BlocwerkDbContext db, Guid sourceUserId, Guid targetUserId)
    {
        var both = await db.HoldScans.AsNoTracking()
            .Where(s => s.UserId == sourceUserId && db.HoldScans.Any(t => t.UserId == targetUserId && t.Id == s.Id))
            .ToListAsync();
        foreach (var source in both)
        {
            var target = await db.HoldScans.AsNoTracking().SingleAsync(t => t.UserId == targetUserId && t.Id == source.Id);
            var loser = IsAhead(source, target) ? target : source;
            await GiveUpAsync(db, loser, targetUserId);
        }

        await db.HoldScans.Where(s => s.UserId == sourceUserId)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.UserId, targetUserId));
        await MoveHoldScanAllowanceAsync(db, sourceUserId, targetUserId);
    }

    private static async Task GiveUpAsync(BlocwerkDbContext db, HoldScan loser, Guid keeperUserId)
    {
        var row = db.HoldScans.Where(s => s.UserId == loser.UserId && s.Id == loser.Id);
        if (loser.Folder is null)
        {
            await row.ExecuteDeleteAsync();
            return;
        }

        await HoldScanRows.MarkDeletedAsync(row, CancellationToken.None);
        var ownId = Guid.NewGuid();
        await row.ExecuteUpdateAsync(s => s.SetProperty(x => x.UserId, keeperUserId).SetProperty(x => x.Id, ownId));
    }

    private static bool IsAhead(HoldScan source, HoldScan target) =>
        Rank(source) > Rank(target)
        || (source.Status == HoldScanStatus.Complete && target.Status == HoldScanStatus.Complete
            && source.CompletedAt > target.CompletedAt);

    private static int Rank(HoldScan scan) => scan.Status switch
    {
        HoldScanStatus.Complete => 3,
        HoldScanStatus.Uploading => 2,
        HoldScanStatus.Broken => 1,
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

    /// <summary>
    /// After the commit: the dropped files go and the records name the new owner. The merge has happened whatever fails
    /// here; the upkeep does what is left.
    /// </summary>
    private async Task SettleHoldScanFilesAsync(Guid targetUserId)
    {
        if (holdScans is null)
        {
            return;
        }

        try
        {
            await holdScans.FinishAsync(targetUserId, CancellationToken.None);
            await holdScans.RewriteRecordsAsync(targetUserId, CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Hold scan files of the merge into {TargetUserId} are left to the upkeep", targetUserId);
        }
    }
}
