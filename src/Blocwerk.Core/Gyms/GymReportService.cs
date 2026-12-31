// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Public;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Gyms;

/// <inheritdoc />
public sealed class GymReportService(
    IDbContextFactory<BlocwerkDbContext> contexts,
    ICurrentUserService currentUser,
    ICommentService comments,
    IBetaVideoService betaVideos,
    ILogger<GymReportService> logger,
    IKioskContext? kiosk = null) : IGymReportService
{
    /// <summary>The refusal for anybody who does not run the gym, and for a gym that is not there.</summary>
    public const string NotAllowed = "Only the gym's admins and moderators can do this.";

    /// <summary>The refusal to close a report again with the other outcome.</summary>
    public const string AlreadyClosed = "This report was already handled in another way.";

    /// <summary>The most reports one list returns.</summary>
    private const int ListLimit = 200;

    /// <inheritdoc />
    public Task<IReadOnlyList<GymReportView>> ListAsync(Guid gymId, bool openOnly, CancellationToken ct = default) =>
        QueueAsync(gymId, openOnly, oldestFirst: false, ct);

    /// <inheritdoc />
    public Task<IReadOnlyList<GymReportView>> OldestOpenAsync(Guid gymId, CancellationToken ct = default) =>
        QueueAsync(gymId, openOnly: true, oldestFirst: true, ct);

    private async Task<IReadOnlyList<GymReportView>> QueueAsync(Guid gymId, bool openOnly, bool oldestFirst, CancellationToken ct)
    {
        var (db, userId) = await OpenAsync(gymId, ct);
        await using var held = db;
        var shown = Visible(db, gymId, userId).Where(r => !openOnly || r.Status == ReportStatus.Open);
        var rows = await (oldestFirst ? shown.OrderBy(r => r.CreatedAt) : shown.OrderByDescending(r => r.CreatedAt))
            .Take(ListLimit)
            .AsNoTracking()
            .ToListAsync(ct);
        if (rows.Count == 0)
        {
            return [];
        }

        var sections = await db.Walls.IgnoreQueryFilters().Where(w => w.GymId == gymId && w.Kind == WallKind.Section).ToDictionaryAsync(w => w.Id, w => w.Name, ct);
        var ids = rows.Where(r => r.TargetKind == ReportTargetKind.Comment).Select(r => r.TargetId).ToArray();
        var there = await db.BoulderComments.IgnoreQueryFilters().Where(c => ids.Contains(c.Id)).Select(c => c.Id).ToListAsync(ct);
        var messageIds = rows.Where(r => r.TargetKind == ReportTargetKind.DisputeMessage).Select(r => r.TargetId).ToArray();
        there.AddRange(await db.GradeDiscussionMessages.IgnoreQueryFilters().Where(m => messageIds.Contains(m.Id)).Select(m => m.Id).ToListAsync(ct));

        // Everybody around in any of the gym's sections, and nobody of them shown: every name goes out of the texts.
        var people = await GuestPeopleQueries.LoadSectionAsync(db, rows[0].WallId!.Value, Guid.Empty, userId, ct);
        var cast = new GuestVisit().Meet(people, GuestNamePart.Whole);
        var nobody = new GuestIdentity(string.Empty, MadeUp: true);
        return rows.ConvertAll(r => new GymReportView(
            r.Id,
            sections.GetValueOrDefault(r.WallId!.Value) ?? string.Empty,
            r.TargetKind,
            r.TargetId,
            r.Reason,
            r.Note,
            HasText(r) ? cast.Clean(r.Snapshot!, nobody) : null,
            r.Status,
            r.CreatedAt,
            r.HandledAt));

        // Not the file name of a clip, which no page shows. Of a comment that is gone its author may be around no more, so
        // their name would stay in it.
        bool HasText(ContentReport r) => r is { Status: ReportStatus.Open, Snapshot: not null }
            && (r.TargetKind == ReportTargetKind.Boulder || there.Contains(r.TargetId));
    }

    /// <inheritdoc />
    public Task DismissAsync(Guid gymId, Guid reportId, CancellationToken ct = default) =>
        HandleAsync(gymId, reportId, ReportStatus.Dismissed, ct);

    /// <inheritdoc />
    public Task RemoveAsync(Guid gymId, Guid reportId, CancellationToken ct = default) =>
        HandleAsync(gymId, reportId, ReportStatus.Removed, ct);

    /// <summary>The reports a gym's queue holds for one of its people: not those about themselves, nor those for the app admins alone.</summary>
    internal static IQueryable<ContentReport> Visible(BlocwerkDbContext db, Guid gymId, Guid viewerId) =>
        ForStaff(db, viewerId).Where(r => db.Walls.IgnoreQueryFilters().Any(w => w.Id == r.WallId && w.GymId == gymId && w.Kind == WallKind.Section));

    /// <summary>The same rule over every gym the person helps run, as one query. No kiosk gate: ask only outside one.</summary>
    internal static IQueryable<ContentReport> OnGymsRunBy(BlocwerkDbContext db, Guid viewerId) =>
        ForStaff(db, viewerId).Where(r => db.Walls.IgnoreQueryFilters().Any(w => w.Id == r.WallId && w.Kind == WallKind.Section
            && db.GymMembers.IgnoreQueryFilters().Any(m => m.GymId == w.GymId && m.UserId == viewerId)));

    private static IQueryable<ContentReport> ForStaff(BlocwerkDbContext db, Guid viewerId) =>
        db.ContentReports.Where(r => !r.AppAdminsOnly && (r.TargetUserId == null || r.TargetUserId != viewerId));

    private async Task HandleAsync(Guid gymId, Guid reportId, ReportStatus outcome, CancellationToken ct)
    {
        var (db, userId) = await OpenAsync(gymId, ct);
        await using var held = db;
        var report = await Visible(db, gymId, userId).FirstOrDefaultAsync(r => r.Id == reportId, ct)
                     ?? throw new InvalidOperationException(ContentReportService.ReportNotFoundMessage);
        if (report.Status != ReportStatus.Open)
        {
            // The same once more is a retry and changes nothing.
            if (report.Status == outcome)
            {
                return;
            }

            throw new UserFacingException(AlreadyClosed);
        }

        if (outcome == ReportStatus.Removed)
        {
            await RemoveContentAsync(report, userId, ct);
        }

        var closed = await ContentReportService.CloseAsync(db, report, outcome, userId, ct);
        logger.LogInformation("Report {ReportId} {Outcome} by {UserId} in gym {GymId} ({Count} closed)", report.Id, outcome, userId, gymId, closed);
    }

    private async Task RemoveContentAsync(ContentReport report, Guid userId, CancellationToken ct)
    {
        try
        {
            await (report.TargetKind switch
            {
                ReportTargetKind.Comment => comments.DeleteCommentAsync(report.TargetId),
                ReportTargetKind.DisputeMessage => RemoveDisputeMessageAsync(report.TargetId, ct),
                ReportTargetKind.BetaVideo => betaVideos.DeleteVideoAsync(report.TargetId),
                _ => TakeDownAsync(report.TargetId, report.WallId!.Value, userId, ct),
            });
        }
        catch (InvalidOperationException ex) when (ex.Message is "Comment not found" or "Beta video not found")
        {
            logger.LogInformation("Reported {Kind} {TargetId} was already gone", report.TargetKind, report.TargetId);
        }
    }

    private async Task RemoveDisputeMessageAsync(Guid messageId, CancellationToken ct)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        await GradeDisputeRemoval.RemoveAsync(db, messageId, logger, ct);
    }

    private async Task TakeDownAsync(Guid boulderId, Guid sectionId, Guid userId, CancellationToken ct)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        db.CurrentUserId = userId;
        if (!await GymClimberAccess.OpenAsync(db, sectionId, userId, SectionAccess.Manage, ct))
        {
            throw new UnauthorizedAccessException(NotAllowed);
        }

        await SectionBoulders.TakeDownAsync(db, boulderId, BoulderTakeDown.ByGym, ct);
    }

    private async Task<(BlocwerkDbContext Db, Guid UserId)> OpenAsync(Guid gymId, CancellationToken ct)
    {
        KioskGuard.EnsureNotKiosk(kiosk, "Reading a gym's reports");
        var user = await currentUser.GetCurrentUserAsync();
        var db = await contexts.CreateDbContextAsync(ct);
        db.CurrentUserId = user.Id;
        if (await GymClimberAccess.RunsGymAsync(db, gymId, user.Id, ct))
        {
            return (db, user.Id);
        }

        await db.DisposeAsync();
        throw new UnauthorizedAccessException(NotAllowed);
    }
}
