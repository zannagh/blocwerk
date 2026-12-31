// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Attention;

/// <summary>
/// What waits, as queries: the count and the list pick the same rows with these. Who may see or answer them is the owning
/// service's and the guards' rule; <see cref="WallAdminGuard.AdministeredWalls"/> is the wall admins' one.
/// </summary>
internal static class AttentionWaiting
{
    /// <summary>The waiting requests to join a public wall the viewer administers.</summary>
    public static IQueryable<WallAccessRequest> AccessRequests(BlocwerkDbContext db, Guid userId)
    {
        var walls = WallAdminGuard.AdministeredWalls(db, userId);
        return db.WallAccessRequests.Where(r => r.Status == AccessRequestStatus.Pending && walls.Contains(r.WallId)
            && db.Walls.IgnoreQueryFilters().Any(w => w.Id == r.WallId && !w.IsDemo));
    }

    /// <summary>The wall updates waiting for review on walls the viewer administers.</summary>
    public static IQueryable<WallRefresh> Updates(BlocwerkDbContext db, Guid userId)
    {
        var walls = WallAdminGuard.AdministeredWalls(db, userId);
        return db.WallRefreshes.Where(r => r.Status == WallRefreshStatus.ReadyToApply && walls.Contains(r.WallId));
    }

    /// <summary>The newly opened gyms nobody has looked at.</summary>
    public static IQueryable<Gym> NewGyms(BlocwerkDbContext db) =>
        db.Gyms.IgnoreQueryFilters().Where(g => g.LookedAtAt == null && !g.IsHidden);

    /// <summary>
    /// The boulders with an open vote that the viewer could decide: their own, those of walls they administer and those of
    /// the gyms they help run. <see cref="GradeDeciders"/> has the last word on each.
    /// </summary>
    public static IQueryable<Guid> VotedBoulders(BlocwerkDbContext db, Guid userId)
    {
        var walls = WallAdminGuard.AdministeredWalls(db, userId);
        return db.GradeVotes.IgnoreQueryFilters()
            .Where(v => !v.Settled && v.Against != null && v.Grade != v.Against)
            .Where(v => !v.Boulder.IsArchived && v.Boulder.TakenDown == null
                && (v.Boulder.Wall.Kind != WallKind.Section || v.Boulder.Wall.IsActive))
            .Where(v => (v.Boulder.CreatedByUserId == userId
                || db.BoulderSetters.IgnoreQueryFilters().Any(s => s.BoulderId == v.BoulderId && s.UserId == userId)
                || walls.Contains(v.Boulder.WallId)
                || db.Walls.IgnoreQueryFilters().Any(w => w.Id == v.Boulder.WallId && w.Kind == WallKind.Section
                    && db.GymMembers.IgnoreQueryFilters().Any(m => m.GymId == w.GymId && m.UserId == userId))))
            .Select(v => v.BoulderId)
            .Distinct();
    }
}
