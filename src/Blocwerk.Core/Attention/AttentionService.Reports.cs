// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Attention;

/// <content>
/// Reports: the app admins' queue, or else the queues of the walls the person administers and of the gyms they help run.
/// Each queue gives its oldest; the oldest of all are listed and the rest only counted.
/// </content>
public sealed partial class AttentionService
{
    /// <summary>The most reports the list holds.</summary>
    internal const int ReportLimit = 200;

    private async Task<int> AddReportsAsync(List<AttentionEntry> found, BlocwerkDbContext db, AttentionViewer viewer, CancellationToken ct)
    {
        var me = viewer.User.Id;
        var shown = new List<AttentionEntry>();
        int open;
        if (viewer.AppAdmin)
        {
            open = await ContentReportService.Visible(db, null, me).CountAsync(r => r.Status == ReportStatus.Open, ct);
            shown.AddRange((await reports.OldestOpenAsync(null, ct)).Select(r => Entry(r, "/administration/reports")));
        }
        else
        {
            open = await AddWallReportsAsync(shown, db, me, ct) + await AddGymReportsAsync(shown, db, me, ct);
        }

        var oldest = shown.OrderBy(e => e.At).ThenBy(e => e.Id).Take(ReportLimit).ToList();
        found.AddRange(oldest);
        return Math.Max(0, open - oldest.Count);
    }

    private async Task<int> AddWallReportsAsync(List<AttentionEntry> shown, BlocwerkDbContext db, Guid me, CancellationToken ct)
    {
        var rows = await ContentReportService.OnWalls(db, WallAdminGuard.AdministeredWalls(db, me), me)
            .Where(r => r.Status == ReportStatus.Open)
            .GroupBy(r => r.WallId!.Value)
            .Select(g => new { WallId = g.Key, Open = g.Count() })
            .ToListAsync(ct);
        foreach (var row in rows)
        {
            var queue = await reports.OldestOpenAsync(row.WallId, ct);
            shown.AddRange(queue.Select(r => Entry(r, $"/walls/{row.WallId}?view=settings")));
        }

        return rows.Sum(r => r.Open);
    }

    private async Task<int> AddGymReportsAsync(List<AttentionEntry> shown, BlocwerkDbContext db, Guid me, CancellationToken ct)
    {
        var rows = await GymReportService.OnGymsRunBy(db, me)
            .Where(r => r.Status == ReportStatus.Open)
            .Join(db.Walls.IgnoreQueryFilters(), r => r.WallId, w => w.Id, (r, w) => new { GymId = w.GymId!.Value, w.Gym!.Name })
            .GroupBy(r => new { r.GymId, r.Name })
            .Select(g => new { g.Key.GymId, g.Key.Name, Open = g.Count() })
            .ToListAsync(ct);
        foreach (var gym in rows)
        {
            var queue = await gymReports.OldestOpenAsync(gym.GymId, ct);
            shown.AddRange(queue.Select(r => Entry(r, gym.GymId, gym.Name)));
        }

        return rows.Sum(r => r.Open);
    }

    private static AttentionEntry Entry(ContentReportView report, string link)
    {
        var about = report.TargetUserName is { } name ? $" · about {name}" : string.Empty;
        return Entry(report.Id, report.TargetKind, report.Reason, report.CreatedAt, link) with
        {
            Text = report.Snapshot ?? report.Note,
            Detail = $"{(report.GymId is null ? "Wall" : "Gym")}: {report.WallName}{about}",
            WallId = report.GymId is null ? report.WallId : null,
            GymId = report.GymId,
        };
    }

    // A gym's queue names nobody, and its texts have the names taken out.
    private static AttentionEntry Entry(GymReportView report, Guid gymId, string gym) =>
        Entry(report.Id, report.TargetKind, report.Reason, report.CreatedAt, $"/gyms/{gymId}/reports") with
        {
            Text = report.Text ?? report.Note,
            Detail = $"Gym: {gym} · {report.SectionName}",
            GymId = gymId,
        };

    private static AttentionEntry Entry(Guid id, ReportTargetKind target, ReportReason reason, DateTimeOffset at, string link) =>
        new(AttentionKind.Report, id, $"{AttentionWords.Reported(target)}: {AttentionWords.Reason(reason)}", at, link)
        {
            LinkText = "Open the report",
        };
}
