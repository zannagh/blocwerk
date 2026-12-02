// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services.Sessions;

/// <summary>
/// Puts an ended session into the history: it is linked to the activity whose logged items it overlaps and gives that
/// activity its times, or, with none, becomes an activity of its own. <see cref="Activity.StartedAt"/> and
/// <see cref="Activity.LastEventAt"/> of an existing activity are never moved, so grouping is unchanged.
/// </summary>
internal static class SessionActivityLink
{
    public static async Task ApplyAsync(BlocwerkDbContext db, ClimbingSession session, DateTimeOffset end, CancellationToken ct)
    {
        // A gym import knows only its date, so a check-in is never part of one.
        var overlapping = await db.Activities
            .Where(a => a.UserId == session.UserId && a.ExternalGymId == null
                && a.StartedAt <= end && a.LastEventAt >= session.StartedAt)
            .ToListAsync(ct);

        if (overlapping.Count == 0)
        {
            session.Activity = Create(session, end);
            db.Activities.Add(session.Activity);
            return;
        }

        var target = overlapping
            .OrderByDescending(a => a.WallId == session.WallId)
            .ThenByDescending(a => a.LastEventAt)
            .First();
        session.Activity = target;

        // With several, giving one of them the whole session would count the others' time twice: all keep their own.
        if (overlapping.Count == 1)
        {
            Extend(target, session.StartedAt, end);
            target.WallId ??= session.WallId;
        }
    }

    private static Activity Create(ClimbingSession session, DateTimeOffset end) => new()
    {
        UserId = session.UserId,
        WallId = session.WallId,
        StartedAt = session.StartedAt,
        LastEventAt = end,
        TimedStart = session.StartedAt,
        TimedEnd = end,
        TimeSource = ActivityTimeSource.LiveSession,
    };

    // Two sessions of one activity cover it from the first start to the last end. Items logged after that end can still
    // join the activity (grouping), but do not move the timed end: an ended session's times win over logged items.
    private static void Extend(Activity activity, DateTimeOffset start, DateTimeOffset end)
    {
        activity.TimedStart = activity.TimedStart is { } earlier && earlier < start ? earlier : start;
        activity.TimedEnd = activity.TimedEnd is { } later && later > end ? later : end;
        activity.TimeSource = ActivityTimeSource.LiveSession;
    }
}
