// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Public.AccessRequests;

/// <content>The admin side: who may not ask again, and taking that back.</content>
public sealed partial class WallAccessRequestService
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<BlockedRequesterItem>> BlockedAsync(Guid wallId, CancellationToken ct = default)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        await AdminAsync(db, wallId, ct);
        var rows = await db.WallAccessRequests.AsNoTracking()
            .Where(r => r.WallId == wallId && r.Status == AccessRequestStatus.Blocked)
            .OrderByDescending(r => r.DecidedAt)
            .Select(r => new { r.Id, r.UserId, r.DecidedAt, AccountCreated = r.User.CreatedAt, r.User.DisplayName, r.User.CustomDisplayName, r.ShowsAccount })
            .ToListAsync(ct);

        var sharing = await PublicSharingConsent.SharingAsync(db, rows.Select(r => r.UserId).ToArray(), ct);
        var now = clock.GetUtcNow();
        var told = rows.Where(r => r.ShowsAccount).Select(r => r.UserId).ToHashSet();

        // An account that took over another one can be blocked twice; it is one line, and one unblock frees it.
        return rows.DistinctBy(r => r.UserId).Select(r => new BlockedRequesterItem(
                r.Id,
                told.Contains(r.UserId) || sharing.Contains(r.UserId) ? Named(r.CustomDisplayName, r.DisplayName) : AccessRequestRules.PrivateName,
                AgeDays(now, r.AccountCreated),
                r.DecidedAt))
            .ToList();
    }

    /// <inheritdoc />
    public async Task UnblockAsync(Guid wallId, Guid requestId, CancellationToken ct = default)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        var admin = await AdminAsync(db, wallId, ct);
        db.CurrentUserId = admin.Id;
        var now = clock.GetUtcNow();
        var unblocked = await db.WallAccessRequests
            .Where(r => r.WallId == wallId && r.Status == AccessRequestStatus.Blocked
                && db.WallAccessRequests.Any(b => b.Id == requestId && b.WallId == wallId && b.Status == AccessRequestStatus.Blocked && b.UserId == r.UserId))
            .ExecuteUpdateAsync(
                s => s.SetProperty(r => r.Status, AccessRequestStatus.Unblocked)
                    .SetProperty(r => r.DecidedAt, now)
                    .SetProperty(r => r.DecidedByUserId, admin.Id),
                ct);
        if (unblocked > 0)
        {
            logger.LogInformation("Request {RequestId} on wall {WallId}: unblocked by admin {AdminId}", requestId, wallId, admin.Id);
        }
    }
}
