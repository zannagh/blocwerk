// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services;

/// <summary>
/// What an account erasure does to content reports. The rows stay, as the moderation history of their walls, and point
/// at the tombstone like the person's comments do; the personal text on them goes.
/// </summary>
internal static class ContentReportErasure
{
    /// <summary>
    /// Blanks the notes the person wrote as a reporter, and the snapshots that are about them: their name on a report
    /// about them as a person, the file name of a beta clip of theirs (the clip itself is erased), and the snapshot of
    /// anything of theirs a report already had removed, where the snapshot is the only copy left. The text of a comment
    /// or boulder still on the wall stays in its snapshot, as the comment and the boulder themselves stay.
    /// </summary>
    /// <param name="db">The erasure's context, inside its transaction.</param>
    /// <param name="userId">The account being erased.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>A task.</returns>
    public static async Task EraseAsync(BlocwerkDbContext db, Guid userId, CancellationToken ct)
    {
        await db.ContentReports
            .Where(r => r.ReporterId == userId && r.Note != null)
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.Note, (string?)null), ct);

        await db.ContentReports
            .Where(r => r.TargetUserId == userId && r.Snapshot != null
                        && (r.TargetKind == ReportTargetKind.Person || r.TargetKind == ReportTargetKind.BetaVideo
                            || r.TargetKind == ReportTargetKind.AccessRequest
                            || r.Status == ReportStatus.Removed))
            .ExecuteUpdateAsync(s => s.SetProperty(r => r.Snapshot, (string?)null), ct);
    }
}
