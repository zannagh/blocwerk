// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services.Sessions;

/// <content>Another own session at the same place then: refused, never joined. One at another place may overlap, as when opening.</content>
public sealed partial class PastSessionChangeService
{
    private static async Task RefuseOverlapAsync(BlocwerkDbContext db, ClimbingSession session, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
    {
        var other = await db.ClimbingSessions.IgnoreQueryFilters()
            .Where(s => s.UserId == session.UserId && s.Id != session.Id && s.WallId == session.WallId && s.GymId == session.GymId
                && s.StartedAt < to && (s.EndedAt == null || s.EndedAt > from))
            .AnyAsync(ct);
        if (!other)
        {
            return;
        }

        var place = session.WallId is { } wallId
            ? await db.Walls.IgnoreQueryFilters().Where(w => w.Id == wallId).Select(w => w.Name).FirstOrDefaultAsync(ct)
            : session.GymId is { } gymId
                ? await db.Gyms.IgnoreQueryFilters().Where(g => g.Id == gymId).Select(g => g.Name).FirstOrDefaultAsync(ct)
                : null;
        throw new UserFacingException(place is null
            ? "You already have a session without a place then."
            : $"You already have a session at {place} then.");
    }
}
