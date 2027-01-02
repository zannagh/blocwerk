// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.HoldScans;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services;

/// <summary>Hold scans when an account is erased.</summary>
public partial class AccountDeletionService
{
    /// <summary>
    /// The scans are given up here; their files go after the commit, and until they have, the rows say where they are.
    /// </summary>
    private static async Task EraseHoldScansAsync(BlocwerkDbContext db, Guid userId, CancellationToken ct)
    {
        await HoldScanRows.MarkDeletedAsync(db.HoldScans.Where(s => s.UserId == userId), ct);
        await db.HoldScans.Where(s => s.UserId == userId && s.Folder == null).ExecuteDeleteAsync(ct);
        await db.HoldScanAllowances.Where(a => a.UserId == userId).ExecuteDeleteAsync(ct);
    }

    private async Task DeleteHoldScanFilesAsync(Guid userId)
    {
        if (holdScans is null)
        {
            return;
        }

        // The account is erased whatever fails here: the rows say what is left, and the upkeep finishes it.
        try
        {
            await holdScans.FinishAsync(userId, CancellationToken.None);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Hold scan files of erased account {UserId} are left to the upkeep", userId);
        }
    }
}
