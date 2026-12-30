// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services;

/// <summary>Wall Training when two accounts become one.</summary>
public partial class AccountMergeService
{
    /// <summary>
    /// The source's training projects follow to the target. A Wall Training switch that is on does not: only an
    /// administrator turns it on, so the source's row goes with the source. One that is off does, over the target's own:
    /// joining accounts is no way back in. The target reads the notice on their own.
    /// </summary>
    private static async Task MoveWallTrainingAsync(BlocwerkDbContext db, Guid sourceUserId, Guid targetUserId)
    {
        // Both accounts are the same person, and the walls moved with them: what they agreed to still stands.
        // First: a photo of a wall being stored now holds its row, so this waits for it and the next line moves it too.
        await db.WallTrainingConsents.IgnoreQueryFilters().Where(c => c.GivenByUserId == sourceUserId)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.GivenByUserId, targetUserId));
        await db.TrainingProjects.Where(p => p.OwnerUserId == sourceUserId)
            .ExecuteUpdateAsync(s => s.SetProperty(p => p.OwnerUserId, targetUserId));
        await KeepTrainingOffAsync(db, sourceUserId, targetUserId);
        await db.TrainingAccesses.Where(a => a.UserId == sourceUserId).ExecuteDeleteAsync();
        await db.TrainingNoticeReads.Where(n => n.UserId == sourceUserId).ExecuteDeleteAsync();
    }

    private static async Task KeepTrainingOffAsync(BlocwerkDbContext db, Guid sourceUserId, Guid targetUserId)
    {
        var off = await db.TrainingAccesses.AsNoTracking().FirstOrDefaultAsync(a => a.UserId == sourceUserId && a.SwitchedOffAt != null);
        if (off is null || await db.TrainingAccesses.AnyAsync(a => a.UserId == targetUserId && a.SwitchedOffAt != null))
        {
            return;
        }

        await db.TrainingAccesses.Where(a => a.UserId == targetUserId).ExecuteDeleteAsync();
        off.UserId = targetUserId;
        db.TrainingAccesses.Add(off);
        await db.SaveChangesAsync();
    }
}
