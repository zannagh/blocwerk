// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services.Sessions;

/// <summary>
/// Closes an open <see cref="ClimbingSession"/>. A session is quiet once nothing was logged in its place for longer than
/// the activity gap (counted from its start, or from the last item of an unbroken chain). One ended while not quiet
/// counts: it ends now and, from <see cref="MinimumLength"/>, enters the history. A quiet one was forgotten: it is
/// closed automatically, ends at the last sign of climbing and touches no activity, because the moment somebody noticed
/// it says nothing about how long they climbed.
/// </summary>
internal static class SessionClosing
{
    /// <summary>The shortest session that enters the history.</summary>
    public static readonly TimeSpan MinimumLength = TimeSpan.FromMinutes(10);

    /// <summary>
    /// Closes a session the climber ends, with End or by starting the next one, from <paramref name="side"/>. Marks the
    /// tracked row; the caller saves.
    /// </summary>
    public static async Task CloseAsync(
        BlocwerkDbContext db, ClimbingSession session, DateTimeOffset now, SessionSide? side, CancellationToken ct = default)
    {
        var lastSign = await LastSignAsync(db, session, now, ct);
        if (IsQuiet(lastSign, now))
        {
            Forget(session, lastSign);
            return;
        }

        session.EndedAt = now;
        session.EndedFrom = side;
        if (now - session.StartedAt >= MinimumLength)
        {
            await SessionActivityLink.ApplyAsync(db, session, now, ct);
        }
    }

    /// <summary>
    /// Closes, as forgotten, a session a read finds quiet, on its own day or a later one: a morning session nobody ended
    /// does not stay open into the evening. One still being climbed, across midnight too, stays live. False when it stays
    /// open. The caller saves.
    /// </summary>
    public static async Task<bool> CloseIfExpiredAsync(BlocwerkDbContext db, ClimbingSession session, DateTimeOffset now, CancellationToken ct = default)
    {
        var lastSign = await LastSignAsync(db, session, now, ct);
        if (!IsQuiet(lastSign, now))
        {
            return false;
        }

        Forget(session, lastSign);
        return true;
    }

    /// <summary>
    /// Closes the session of a climber who left the wall, was removed from it or became a guest of it: never their own
    /// End, so it counts as forgotten however recent. The caller saves.
    /// </summary>
    public static async Task CloseForLostWallAsync(BlocwerkDbContext db, ClimbingSession session, DateTimeOffset now, CancellationToken ct = default) =>
        Forget(session, await LastSignAsync(db, session, now, ct));

    /// <summary>When <see cref="CloseIfExpiredAsync"/> would close it if nothing more happened: once it is quiet.</summary>
    public static async Task<DateTimeOffset> ClosesAtAsync(BlocwerkDbContext db, ClimbingSession session, DateTimeOffset now, CancellationToken ct = default) =>
        await LastSignAsync(db, session, now, ct) + ActivityGrouping.Gap;

    private static bool IsQuiet(DateTimeOffset lastSign, DateTimeOffset now) => now - lastSign > ActivityGrouping.Gap;

    private static void Forget(ClimbingSession session, DateTimeOffset lastSign)
    {
        session.EndedAt = lastSign;
        session.AutoClosed = true;
    }

    // The last item logged on the session's wall, or in its gym (by grade, or on one of its walls), in an unbroken chain from its start, or from the climber's last "still
    // climbing" (no pause longer than the activity gap), else that moment itself. What was logged on a later visit is not part of this session.
    private static async Task<DateTimeOffset> LastSignAsync(BlocwerkDbContext db, ClimbingSession session, DateTimeOffset now, CancellationToken ct)
    {
        var from = session.KeptAt ?? session.StartedAt;

        // Past the filters, by explicit owner and wall: an admin removing the climber closes their session too.
        // A gym session: also what was logged on a boulder of one of the gym's walls.
        var gymId = session.GymId;
        var logged = await db.Attempts
            .IgnoreQueryFilters()
            .Where(a => a.UserId == session.UserId && a.Timestamp >= from && a.Timestamp <= now
                && (gymId == null ? a.Boulder.WallId == session.WallId : a.Boulder.Wall.GymId == gymId))
            .Select(a => a.Timestamp)
            .ToListAsync(ct);
        if (session.WallId is null)
        {
            // In its gym; a session in no place counts the climbs logged without a gym, never those of a deleted gym.
            logged.AddRange(await db.GymAscents
                .Where(a => a.UserId == session.UserId && (gymId == null ? a.WithoutGym : a.GymId == gymId) && a.LoggedAt >= from && a.LoggedAt <= now)
                .Select(a => a.LoggedAt)
                .ToListAsync(ct));
        }

        var last = from;
        foreach (var timestamp in logged.Order())
        {
            if (timestamp - last > ActivityGrouping.Gap)
            {
                break;
            }

            last = timestamp;
        }

        return last;
    }
}
