// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Gyms;

/// <summary>Deletes what nobody needs any more: invitations that ran out, and suggestions their author took back.</summary>
internal static class GymLeftovers
{
    /// <summary>
    /// One sweep; returns the rows deleted. A suggestion taken back stays while it counts towards
    /// <see cref="GymRequestService.DailyLimit"/>: otherwise asking and taking back would send e-mails without end.
    /// </summary>
    public static async Task<int> SweepAsync(BlocwerkDbContext db, DateTimeOffset now, CancellationToken ct)
    {
        var counted = now.AddDays(-1);
        var invitations = await db.GymInvitations.IgnoreQueryFilters().Where(i => i.ExpiresAt <= now).ExecuteDeleteAsync(ct);
        var suggestions = await db.GymRequests.IgnoreQueryFilters()
            .Where(r => r.Status == GymRequestStatus.Withdrawn && r.CreatedAt <= counted).ExecuteDeleteAsync(ct);
        var claims = await db.GymClaims.IgnoreQueryFilters()
            .Where(c => c.Status == GymRequestStatus.Withdrawn && c.CreatedAt <= counted).ExecuteDeleteAsync(ct);
        return invitations + suggestions + claims;
    }
}
