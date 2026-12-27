// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Helpers;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services.Activities;

/// <content>Where a moved climb goes, and what becomes of the activity it left.</content>
public sealed partial class LogMoveService
{
    // An own ended session at the climb's place whose window holds the new time takes it; else the day's climbing there, as
    // for any climb logged without a session; else a new activity. No session is ever made up for it.
    private static async Task<(Guid ActivityId, Guid? SessionId, LogPlace Place)> TargetAsync(
        BlocwerkDbContext db, IMovableLog log, DateTimeOffset instant, Guid userId, CancellationToken ct)
    {
        var place = log.Place;
        var sessions = db.ClimbingSessions.Where(s => s.UserId == userId && s.ActivityId != null
            && s.EndedAt != null && s.StartedAt <= instant && s.EndedAt >= instant);
        sessions = place.WallId is { } wallId
            ? sessions.Where(s => s.WallId == wallId)
            : sessions.Where(s => s.WallId == null && s.GymId == place.GymId);
        var session = await sessions.OrderByDescending(s => s.StartedAt).FirstOrDefaultAsync(ct);
        if (session is not null && await db.Activities.FirstOrDefaultAsync(a => a.Id == session.ActivityId, ct) is { } activity)
        {
            // As grouping does for an item at the edge of its activity.
            activity.StartedAt = instant < activity.StartedAt ? instant : activity.StartedAt;
            activity.LastEventAt = instant > activity.LastEventAt ? instant : activity.LastEventAt;
            return (activity.Id, session.Id, place);
        }

        // An activity whose span already holds the time comes before the nearest one grouping would pick: so Undo finds the
        // activity the climb came from (its times are never shrunk), not a neighbour of the same day.
        var holding = await db.Activities
            .Where(a => a.UserId == userId && a.StartedAt <= instant && a.LastEventAt >= instant)
            .OrderByDescending(a => a.StartedAt)
            .FirstOrDefaultAsync(ct);
        if (holding is not null)
        {
            holding.WallId ??= place.WallId;
            return (holding.Id, null, place);
        }

        var time = log.Time;
        var id = await ActivityGrouping.ResolveActivityIdAsync(db, userId, time.Stored, place.WallId, time.IsWallClock);
        return (id, null, place);
    }

    // Removed with its sessions when nothing is left in it and nobody put anything into it by hand. Its times are not
    // shrunk when climbs remain: nothing else shrinks them, and Undo has to find it again by them.
    private static async Task<bool> RemoveIfEmptyAsync(BlocwerkDbContext db, Activity old, CancellationToken ct)
    {
        var id = old.Id;
        if (old.DurationMinutes != null || old.HealthStart != null || old.Effort != null || old.SessionRating != null
            || await HoldsAnythingAsync(db, id, ct))
        {
            return false;
        }

        // A session added afterwards has a typed length; one open for logging or still running is in use.
        var sessions = await db.ClimbingSessions.IgnoreQueryFilters().Where(s => s.ActivityId == id).ToListAsync(ct);
        if (sessions.Any(s => s.AddedAfterwards || s.LoggingOpenedAt != null || s.EndedAt == null))
        {
            return false;
        }

        db.ClimbingSessions.RemoveRange(sessions);
        db.Activities.Remove(old);
        await db.SaveChangesAsync(ct);
        return true;
    }

    private static async Task<bool> HoldsAnythingAsync(BlocwerkDbContext db, Guid id, CancellationToken ct) =>
        await db.Attempts.IgnoreQueryFilters().AnyAsync(a => a.ActivityId == id, ct)
        || await db.GymAscents.IgnoreQueryFilters().AnyAsync(a => a.ActivityId == id, ct)
        || await db.HangboardSessions.IgnoreQueryFilters().AnyAsync(h => h.ActivityId == id, ct)
        || await db.PullupSessions.IgnoreQueryFilters().AnyAsync(p => p.ActivityId == id, ct)
        || await db.ExternalAscents.IgnoreQueryFilters().AnyAsync(e => e.ActivityId == id, ct);
}
