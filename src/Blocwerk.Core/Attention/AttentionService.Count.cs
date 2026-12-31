// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.HoldProducts;
using Blocwerk.Core.WallTraining.Bundles;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Attention;

/// <content>The count, on every page: one query for what an app admin decides, one for the person's walls, one for votes.</content>
public sealed partial class AttentionService
{
    /// <inheritdoc />
    public async Task<int> CountAsync(CancellationToken ct = default)
    {
        if (await ViewerAsync(ct) is not { } viewer)
        {
            return 0;
        }

        await using var db = await OpenAsync(viewer.User.Id, ct);
        var count = await WallCountAsync(db, viewer, ct);
        if (viewer.AppAdmin)
        {
            count += await AdminCountAsync(db, viewer.User.Id, ct);
        }

        return count + (await AttentionDisputes.DecidableAsync(db, viewer.User.Id, ct)).Count;
    }

    // Requests to join, updates to review and, for who is no app admin, reports about their walls.
    private async Task<int> WallCountAsync(BlocwerkDbContext db, AttentionViewer viewer, CancellationToken ct)
    {
        var me = viewer.User.Id;

        // Built before the query: a call inside the projection would run as a query of its own.
        var joins = AttentionWaiting.AccessRequests(db, me).Where(r => publicWalls.Enabled);
        var updates = AttentionWaiting.Updates(db, me).Select(r => r.WallId).Distinct();
        var reported = ContentReportService.OnWalls(db, WallAdminGuard.AdministeredWalls(db, me), me)
            .Where(r => r.Status == ReportStatus.Open && !viewer.AppAdmin);
        var inGyms = GymReportService.OnGymsRunBy(db, me).Where(r => r.Status == ReportStatus.Open && !viewer.AppAdmin);
        var found = await db.Users.IgnoreQueryFilters().Where(u => u.Id == me)
            .Select(u => new { Joins = joins.Count(), Updates = updates.Count(), Reports = reported.Count(), GymReports = inGyms.Count() })
            .FirstOrDefaultAsync(ct);
        return found is null ? 0 : found.Joins + found.Updates + found.Reports + found.GymReports;
    }

    private static async Task<int> AdminCountAsync(BlocwerkDbContext db, Guid me, CancellationToken ct)
    {
        var reported = ContentReportService.Visible(db, null, me).Where(r => r.Status == ReportStatus.Open);
        var products = HoldProductAdminService.Waiting(db);
        var changed = HoldProductAdminService.ChangedOnWalls(db).Select(o => o.ProductId).Distinct();
        var photos = TrainingReviewService.Waiting(db);
        var newGyms = AttentionWaiting.NewGyms(db);
        var found = await db.Users.IgnoreQueryFilters().Where(u => u.Id == me)
            .Select(u => new
            {
                Reports = reported.Count(),
                Suggestions = db.GymRequests.Count(r => r.Status == GymRequestStatus.Pending),
                Claims = db.GymClaims.Count(c => c.Status == GymRequestStatus.Pending),
                Walls = db.WallRequests.Count(r => r.Status == WallRequestStatus.Pending),
                Products = products.Count(),
                Changed = changed.Count(),
                Photos = photos.Any() ? 1 : 0,
                Gyms = newGyms.Count(),
            })
            .FirstOrDefaultAsync(ct);
        return found is null
            ? 0
            : found.Reports + found.Suggestions + found.Claims + found.Walls + found.Products + found.Changed + found.Photos + found.Gyms;
    }
}
