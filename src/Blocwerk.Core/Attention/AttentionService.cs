// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Allowances;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Public.AccessRequests;
using Blocwerk.Core.Refresh;
using Blocwerk.Core.Services;
using Blocwerk.Core.WallTraining.Bundles;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Attention;

/// <inheritdoc cref="IAttentionService"/>
public sealed partial class AttentionService(
    IDbContextFactory<BlocwerkDbContext> contexts,
    ICurrentUserService currentUser,
    PublicWallsSwitch publicWalls,
    IContentReportService reports,
    IWallAccessRequestService accessRequests,
    IGymRequestService gymRequests,
    IGymClaimService gymClaims,
    IWallAllowanceService allowances,
    IGymService gyms,
    IGymReportService gymReports,
    IWallRefreshService refreshes,
    IKioskContext? kiosk = null) : IAttentionService
{
    /// <inheritdoc />
    public async Task<AttentionList> ListAsync(CancellationToken ct = default)
    {
        if (await ViewerAsync(ct) is not { } viewer)
        {
            return AttentionList.Empty;
        }

        var found = new List<AttentionEntry>();
        var moreReports = 0;
        await using (var db = await OpenAsync(viewer.User.Id, ct))
        {
            moreReports = await AddReportsAsync(found, db, viewer, ct);
            await AddAccessRequestsAsync(found, db, viewer, ct);
            await AddUpdatesAsync(found, db, viewer, ct);
            await AddDisputesAsync(found, db, viewer, ct);
            if (viewer.AppAdmin)
            {
                await AddAskingAsync(found, db, ct);
                await AddApprovalsAsync(found, db, ct);
                await AddNewGymsAsync(found, db, ct);
            }
        }

        var entries = found.OrderBy(e => AttentionGroups.Of(e.Kind)).ThenBy(e => e.Kind).ThenBy(e => e.At).ThenBy(e => e.Id).ToList();
        return new AttentionList(entries, moreReports);
    }

    // Nothing at all for a kiosk tablet, a visitor link, somebody signed out and an account that may not act.
    private async Task<AttentionViewer?> ViewerAsync(CancellationToken ct)
    {
        if (kiosk?.IsKiosk == true || KioskViewing.IsVisitor(kiosk))
        {
            return null;
        }

        User user;
        try
        {
            user = await currentUser.GetCurrentUserAsync();
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }

        if (user.IsSuspended || user.DeletedAt is not null)
        {
            return null;
        }

        await using var db = await contexts.CreateDbContextAsync(ct);
        return db.KioskWallId is not null ? null : new AttentionViewer(user, await AppAdminGuard.IsAppAdminAsync(db, user.Id, ct));
    }

    private async Task<BlocwerkDbContext> OpenAsync(Guid userId, CancellationToken ct)
    {
        var db = await contexts.CreateDbContextAsync(ct);
        db.CurrentUserId = userId;
        return db;
    }
}
