// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services;

/// <summary>The note to the app admins that a person blocked another.</summary>
public sealed partial class ContentReportService
{
    /// <inheritdoc />
    public async Task<ContentReport?> FileBlockAsync(Guid blockedUserId, Guid wallId, CancellationToken ct = default)
    {
        var user = await currentUser.GetCurrentUserAsync();
        await using var db = await contexts.CreateDbContextAsync(ct);
        db.CurrentUserId = user.Id;

        var request = new ContentReportRequest(ReportTargetKind.Person, blockedUserId, wallId, ReportReason.Blocked, null);
        var target = await ContentReportTargets.FindAsync(db, request, ct);
        if (target is null || target.UserId == user.Id)
        {
            return null;
        }

        var existing = await db.ContentReports.FirstOrDefaultAsync(
            r => r.ReporterId == user.Id && r.TargetKind == ReportTargetKind.Person && r.TargetId == blockedUserId
                 && r.Status == ReportStatus.Open,
            ct);
        if (existing is not null)
        {
            return existing;
        }

        // App admins only: a block is not something the wall's admins need to act on.
        var report = new ContentReport
        {
            ReporterId = user.Id,
            WallId = target.WallId,
            TargetKind = ReportTargetKind.Person,
            TargetId = blockedUserId,
            TargetUserId = blockedUserId,
            Reason = ReportReason.Blocked,
            Snapshot = ContentReportTargets.Clip(target.Snapshot),
            AppAdminsOnly = true,
        };
        db.ContentReports.Add(report);
        await db.SaveChangesAsync(ct);
        logger.LogInformation("Block of {UserId} filed as report {ReportId}", blockedUserId, report.Id);

        await NotifyAsync(db, report, [], user, ct);
        return report;
    }
}
