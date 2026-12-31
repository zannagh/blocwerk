// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services;

/// <summary>
/// The admins' queues. A wall admin sees their wall's reports except those filed about one of the wall's admins and those
/// about themselves, and never the reporter; an app admin sees every report but those about themselves, with the reporter.
/// </summary>
public sealed partial class ContentReportService
{
    /// <summary>The answer for a report that does not exist or that the caller may not see.</summary>
    public const string ReportNotFoundMessage = "Report not found";

    /// <summary>The most reports one list returns.</summary>
    private const int ListLimit = 200;

    /// <inheritdoc />
    public Task<IReadOnlyList<ContentReportView>> ListAsync(Guid? wallId, bool openOnly, CancellationToken ct = default) =>
        QueueAsync(wallId, openOnly, oldestFirst: false, ct);

    /// <inheritdoc />
    public Task<IReadOnlyList<ContentReportView>> OldestOpenAsync(Guid? wallId, CancellationToken ct = default) =>
        QueueAsync(wallId, openOnly: true, oldestFirst: true, ct);

    private async Task<IReadOnlyList<ContentReportView>> QueueAsync(Guid? wallId, bool openOnly, bool oldestFirst, CancellationToken ct)
    {
        var user = await currentUser.GetCurrentUserAsync();
        await using var db = await contexts.CreateDbContextAsync(ct);
        db.CurrentUserId = user.Id;
        await EnsureAdminAsync(db, wallId, user.Id, ct);

        var shown = Visible(db, wallId, user.Id).Where(r => !openOnly || r.Status == ReportStatus.Open);
        var rows = await (oldestFirst ? shown.OrderBy(r => r.CreatedAt) : shown.OrderByDescending(r => r.CreatedAt))
            .Take(ListLimit)
            .ToListAsync(ct);
        return await ViewsAsync(db, rows, withReporter: wallId is null, ct);
    }

    /// <inheritdoc />
    public async Task<int> CountOpenAsync(Guid? wallId, CancellationToken ct = default)
    {
        var user = await currentUser.GetCurrentUserAsync();
        await using var db = await contexts.CreateDbContextAsync(ct);
        db.CurrentUserId = user.Id;
        await EnsureAdminAsync(db, wallId, user.Id, ct);
        return await Visible(db, wallId, user.Id).CountAsync(r => r.Status == ReportStatus.Open, ct);
    }

    /// <inheritdoc />
    public Task<ContentReportView> DismissAsync(Guid? wallId, Guid reportId, CancellationToken ct = default) =>
        HandleAsync(wallId, reportId, ReportStatus.Dismissed, ct);

    /// <inheritdoc />
    public Task<ContentReportView> RemoveAsync(Guid? wallId, Guid reportId, CancellationToken ct = default) =>
        HandleAsync(wallId, reportId, ReportStatus.Removed, ct);

    private async Task<ContentReportView> HandleAsync(Guid? wallId, Guid reportId, ReportStatus outcome, CancellationToken ct)
    {
        var user = await currentUser.GetCurrentUserAsync();
        await using var db = await contexts.CreateDbContextAsync(ct);
        db.CurrentUserId = user.Id;
        await EnsureAdminAsync(db, wallId, user.Id, ct);

        // An app admin moderates every wall, also one where they are a guest member.
        db.GuestWritesAllowed = wallId is null;

        var report = await Visible(db, wallId, user.Id).FirstOrDefaultAsync(r => r.Id == reportId, ct)
                     ?? throw new InvalidOperationException(ReportNotFoundMessage);
        if (outcome == ReportStatus.Removed)
        {
            await RemoveContentAsync(db, report, user.Id, ct);
            await DeclineReportedRequestAsync(db, report, user.Id, ct);
        }

        var closed = await CloseAsync(db, report, outcome, user.Id, ct);
        logger.LogInformation("Report {ReportId} {Outcome} by {UserId} ({Count} closed)", report.Id, outcome, user.Id, closed);
        return (await ViewsAsync(db, [report], withReporter: wallId is null, ct))[0];
    }

    /// <summary>Closes the report, and with it every other open one on something that was removed.</summary>
    /// <returns>How many were closed.</returns>
    internal static async Task<int> CloseAsync(BlocwerkDbContext db, ContentReport report, ReportStatus outcome, Guid adminId, CancellationToken ct)
    {
        var closing = new List<ContentReport> { report };
        if (outcome == ReportStatus.Removed)
        {
            closing.AddRange(await db.ContentReports
                .Where(r => r.Id != report.Id && r.TargetKind == report.TargetKind && r.TargetId == report.TargetId && r.Status == ReportStatus.Open)
                .ToListAsync(ct));
        }

        var now = DateTimeOffset.UtcNow;
        foreach (var row in closing)
        {
            row.Status = outcome;
            row.HandledById = adminId;
            row.HandledAt = now;
        }

        await db.SaveChangesAsync(ct);
        return closing.Count;
    }

    // "Remove" on a reported request to join a wall declines it (it stays a decline: the requester reads "not accepted").
    private static async Task DeclineReportedRequestAsync(BlocwerkDbContext db, ContentReport report, Guid adminId, CancellationToken ct)
    {
        if (report.TargetKind != ReportTargetKind.AccessRequest)
        {
            return;
        }

        var now = DateTimeOffset.UtcNow;
        await db.WallAccessRequests
            .Where(r => r.Id == report.TargetId && r.WallId == report.WallId && r.Status == AccessRequestStatus.Pending)
            .ExecuteUpdateAsync(
                s => s.SetProperty(r => r.Status, AccessRequestStatus.Declined)
                    .SetProperty(r => r.DecidedAt, now)
                    .SetProperty(r => r.DecidedByUserId, adminId)
                    .SetProperty(r => r.Note, (string?)null)
                    .SetProperty(r => r.ShownName, (string?)null),
                ct);
    }

    /// <summary>Deletes a reported comment, clip or photo, or hides a gym, through its own service, and takes down a boulder of a gym's section; one already gone counts as removed.</summary>
    private async Task RemoveContentAsync(BlocwerkDbContext db, ContentReport report, Guid userId, CancellationToken ct)
    {
        try
        {
            switch (report.TargetKind)
            {
                case ReportTargetKind.Comment:
                    await comments.DeleteCommentAsync(report.TargetId);
                    break;
                case ReportTargetKind.DisputeMessage:
                    await Grades.GradeDisputeRemoval.RemoveAsync(db, report.TargetId, logger, ct);
                    break;
                case ReportTargetKind.BetaVideo:
                    await betaVideos.DeleteVideoAsync(report.TargetId);
                    break;
                case ReportTargetKind.GalleryImage:
                    await wallImages.DeleteImageAsync(report.TargetId, userId, ct);
                    break;
                case ReportTargetKind.Boulder:
                    await SectionBoulders.TakeDownAsync(db, report.TargetId, BoulderTakeDown.ByAppAdmin, ct);
                    break;
                case ReportTargetKind.Gym:
                    await gyms.SetHiddenAsync(report.TargetId, true, ct);
                    break;
            }
        }
        catch (InvalidOperationException ex) when (ex.Message is "Comment not found" or "Beta video not found" or "Wall image not found" or GymService.NotFoundMessage)
        {
            logger.LogInformation("Reported {Kind} {TargetId} was already gone", report.TargetKind, report.TargetId);
        }
    }

    private static async Task EnsureAdminAsync(BlocwerkDbContext db, Guid? wallId, Guid userId, CancellationToken ct)
    {
        if (wallId is { } wall)
        {
            await WallAdminGuard.EnsureWallAdminAsync(db, wall, userId, ct);
            return;
        }

        if (db.KioskWallId is not null)
        {
            throw new KioskRestrictedException("The installation's report queue is not available from a kiosk tablet.");
        }

        await AppAdminGuard.EnsureAppAdminAsync(db, userId, ct);
    }

    /// <summary>
    /// A wall's queue leaves out the reports only app admins see. Every queue leaves out the reports about the viewer:
    /// whoever was promoted to the wall's admins after being reported, or is an app admin, never reads or handles them
    /// (a report about the only app admin then waits for another one).
    /// </summary>
    internal static IQueryable<ContentReport> Visible(BlocwerkDbContext db, Guid? wallId, Guid viewerId)
    {
        var notAboutViewer = db.ContentReports.Where(r => r.TargetUserId == null || r.TargetUserId != viewerId);
        return wallId is { } wall ? notAboutViewer.Where(r => r.WallId == wall && !r.AppAdminsOnly) : notAboutViewer;
    }

    /// <summary>The queues of several walls at once, under the same rule as one wall's.</summary>
    internal static IQueryable<ContentReport> OnWalls(BlocwerkDbContext db, IQueryable<Guid> wallIds, Guid viewerId) =>
        Visible(db, null, viewerId).Where(r => r.WallId != null && wallIds.Contains(r.WallId.Value) && !r.AppAdminsOnly);

    private static async Task<IReadOnlyList<ContentReportView>> ViewsAsync(
        BlocwerkDbContext db, IReadOnlyList<ContentReport> rows, bool withReporter, CancellationToken ct)
    {
        var wallIds = rows.Select(r => r.WallId).OfType<Guid>().Distinct().ToList();
        var gymIds = rows.Select(r => r.GymId).OfType<Guid>().Distinct().ToList();
        var userIds = rows.Select(r => r.TargetUserId).OfType<Guid>().Concat(rows.Select(r => r.ReporterId)).Distinct().ToList();
        var walls = await db.Walls.IgnoreQueryFilters().Where(w => wallIds.Contains(w.Id)).ToDictionaryAsync(w => w.Id, w => new { w.Name, w.Kind }, ct);
        var gymNames = await db.Gyms.Where(g => gymIds.Contains(g.Id)).ToDictionaryAsync(g => g.Id, g => g.Name, ct);
        var users = await db.Users.IgnoreQueryFilters()
            .Where(u => userIds.Contains(u.Id))
            .Select(u => new User { Id = u.Id, Identifier = string.Empty, DisplayName = u.DisplayName, CustomDisplayName = u.CustomDisplayName })
            .ToDictionaryAsync(u => u.Id, ct);
        return rows.Select(r => new ContentReportView(
                r.Id,
                r.WallId ?? Guid.Empty,
                (r.GymId is { } gym ? gymNames.GetValueOrDefault(gym) : walls.GetValueOrDefault(r.WallId ?? Guid.Empty)?.Name) ?? string.Empty,
                r.TargetKind,
                r.TargetId,
                r.TargetKind == ReportTargetKind.AccessRequest ? null : r.TargetUserId,
                r.TargetKind != ReportTargetKind.AccessRequest && r.TargetUserId is { } t && users.TryGetValue(t, out var target) ? target.Name : null,
                r.Reason,
                r.Note,
                r.Snapshot,
                r.Status,
                r.CreatedAt,
                r.HandledAt,
                withReporter ? r.ReporterId : null,
                withReporter && users.TryGetValue(r.ReporterId, out var reporter) ? reporter.Name : null,
                r.GymId,
                walls.GetValueOrDefault(r.WallId ?? Guid.Empty)?.Kind == WallKind.Section))
            .ToList();
    }
}
