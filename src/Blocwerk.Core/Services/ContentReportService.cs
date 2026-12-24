// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services;

/// <summary>Files reports and fans them out; the queues are in <c>ContentReportService.Queue.cs</c>.</summary>
public sealed partial class ContentReportService(
    IDbContextFactory<BlocwerkDbContext> contexts,
    ICurrentUserService currentUser,
    ICommentService comments,
    IBetaVideoService betaVideos,
    IWallImageService wallImages,
    IGymService gyms,
    ILogger<ContentReportService> logger,
    IPushNotificationService? push = null,
    IEmailSender? mail = null,
    IKioskContext? kiosk = null) : IContentReportService
{
    /// <summary>How many reports one account may file in 24 hours.</summary>
    public const int DailyLimit = 20;

    /// <summary>The refusal of a report on the reporter's own content.</summary>
    public const string OwnContentMessage = "You can't report your own content.";

    /// <summary>The refusal of a note that is too long.</summary>
    public const string NoteTooLongMessage = "The note can be at most 500 characters.";

    /// <inheritdoc />
    public async Task<ContentReport> FileAsync(ContentReportRequest request, CancellationToken ct = default)
    {
        if (kiosk is { IsKiosk: true })
        {
            throw new KioskRestrictedException("Reporting is not available from a kiosk tablet.");
        }

        var note = Validate(request);
        var user = await currentUser.GetCurrentUserAsync();
        await using var db = await contexts.CreateDbContextAsync(ct);
        db.CurrentUserId = user.Id;

        var target = await ContentReportTargets.FindAsync(db, request, ct)
                     ?? await ContentReportTargets.FindInSectionAsync(db, request, ct)
                     ?? throw new InvalidOperationException("Content not found");
        if (target.UserId == user.Id)
        {
            throw new UserFacingException(OwnContentMessage);
        }

        await using var held = await LimitLock.HoldPersonAsync(db, user.Id, ct);
        if (await OpenReportOrLimitAsync(db, user.Id, request, ct) is { } existing)
        {
            return existing;
        }

        var wallAdmins = target switch
        {
            { WallId: { } section, InSection: true } => await SectionStaffIdsAsync(db, section, ct),
            { WallId: { } wall } => await PushNotificationService.WallAdminIdsAsync(db, wall),
            _ => [],
        };
        var report = new ContentReport
        {
            ReporterId = user.Id,
            WallId = target.WallId,
            GymId = target.GymId,
            TargetKind = request.Kind,
            TargetId = request.TargetId,
            TargetUserId = target.UserId,
            Reason = request.Reason,
            Note = note,
            Snapshot = ContentReportTargets.Clip(target.Snapshot),
            AppAdminsOnly = target.GymId is not null || (target.UserId is { } author && wallAdmins.Contains(author)),
        };
        db.ContentReports.Add(report);

        // From here on nothing is cancelled: a report that is stored has to be announced.
        await db.SaveChangesAsync(CancellationToken.None);
        await held.CommitAsync(CancellationToken.None);
        logger.LogInformation("Report {ReportId} filed on {Kind} {TargetId} of wall {WallId} or gym {GymId}", report.Id, report.TargetKind, report.TargetId, report.WallId, report.GymId);

        await NotifyAsync(db, report, report.AppAdminsOnly ? [] : wallAdmins, user, target.InSection);
        return report;
    }

    /// <summary>The app admins: live, unsuspended accounts with the installation's admin role.</summary>
    internal static Task<List<Guid>> AppAdminIdsAsync(BlocwerkDbContext db, CancellationToken ct) =>
        db.Users.IgnoreQueryFilters()
            .Where(u => u.Role == IdentityRole.Admin && u.DeletedAt == null && u.SuspendedAt == null)
            .Select(u => u.Id)
            .ToListAsync(ct);

    // The gym's admins and moderators, who can both take content down there.
    private static Task<List<Guid>> SectionStaffIdsAsync(BlocwerkDbContext db, Guid sectionId, CancellationToken ct) =>
        db.GymMembers.IgnoreQueryFilters()
            .Where(m => db.Walls.Any(w => w.Id == sectionId && w.GymId == m.GymId) && m.User.DeletedAt == null && m.User.SuspendedAt == null)
            .Select(m => m.UserId)
            .ToListAsync(ct);

    /// <summary>The reporter's open report on the same thing, or null; throws past the daily limit.</summary>
    private static async Task<ContentReport?> OpenReportOrLimitAsync(BlocwerkDbContext db, Guid reporterId, ContentReportRequest request, CancellationToken ct)
    {
        var existing = await db.ContentReports.FirstOrDefaultAsync(
            r => r.ReporterId == reporterId && r.TargetKind == request.Kind && r.TargetId == request.TargetId && r.Status == ReportStatus.Open,
            ct);
        if (existing is not null)
        {
            return existing;
        }

        // Blocks file their own reports; they are no reports the person wrote, so they never use up the limit.
        var since = DateTimeOffset.UtcNow.AddDays(-1);
        var filed = await db.ContentReports.CountAsync(
            r => r.ReporterId == reporterId && r.Reason != ReportReason.Blocked && r.CreatedAt > since, ct);
        return filed >= DailyLimit
            ? throw new ContentReportLimitException()
            : null;
    }

    private static string? Validate(ContentReportRequest request)
    {
        if (!Enum.IsDefined(request.Kind) || !Enum.IsDefined(request.Reason) || request.Reason == ReportReason.Blocked
            || request.TargetId == Guid.Empty)
        {
            throw new UserFacingException("kind, targetId and reason must name something that can be reported.");
        }

        var note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim();
        return note is { Length: > ContentReport.NoteMaxLength } ? throw new UserFacingException(NoteTooLongMessage) : note;
    }

    // Takes no cancellation: the report is stored, and sending it again tells nobody (it is open already). So the admins
    // hear of it also when the reporter's connection breaks off here.
    private async Task NotifyAsync(BlocwerkDbContext db, ContentReport report, List<Guid> wallAdmins, User reporter, bool inSection = false)
    {
        var appAdmins = await AppAdminIdsAsync(db, CancellationToken.None);
        var toWall = wallAdmins.Where(id => id != reporter.Id && id != report.TargetUserId).ToList();
        var toApp = appAdmins.Where(id => id != reporter.Id && id != report.TargetUserId && !toWall.Contains(id)).ToList();
        if (push is not null)
        {
            await (report.WallId is { } wallId ? push.NotifyContentReportedAsync(wallId, toWall, toApp) : push.NotifyGymReportedAsync(toApp));
        }

        if (mail is { IsConfigured: true })
        {
            var place = report.GymId is { } gymId
                ? await db.Gyms.IgnoreQueryFilters().Where(g => g.Id == gymId).Select(g => g.Name).FirstOrDefaultAsync()
                : await db.Walls.IgnoreQueryFilters().Where(w => w.Id == report.WallId).Select(w => w.Name).FirstOrDefaultAsync();
            await ContentReportMail.SendAsync(mail, report, place ?? string.Empty, reporter.Name, inSection, logger);
        }
    }
}
