// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Helpers;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services.Sessions;

/// <summary>
/// What a past session's entry holds. A climb carries only its entry, not its session: the session can be moved only when
/// its entry holds nothing but the session's own climbs, at its place and inside its window.
/// </summary>
internal static class PastSessionContents
{
    /// <summary>The refusal of an entry that holds anything besides this session's own climbs.</summary>
    public const string HoldsMoreMessage = "This entry holds more than this session.";

    // Climbs logged into a past session sit up to a minute after its end, a millisecond apart (AttemptService.Past).
    private static readonly TimeSpan Reach = TimeSpan.FromMinutes(1);

    /// <summary>The session's climbs, tracked, oldest first; refuses an entry that holds more.</summary>
    /// <param name="db">The change's context.</param>
    /// <param name="session">The session, at its old times.</param>
    /// <param name="activityId">Its entry.</param>
    /// <param name="zone">The climber's zone.</param>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>The climbs.</returns>
    public static async Task<List<SessionClimb>> ReadAsync(
        BlocwerkDbContext db, ClimbingSession session, Guid activityId, TimeZoneInfo zone, CancellationToken ct)
    {
        if (await HoldsOtherThingsAsync(db, session.Id, activityId, ct))
        {
            throw new UserFacingException(HoldsMoreMessage);
        }

        var attempts = await db.Attempts.IgnoreQueryFilters().Include(a => a.Boulder).ThenInclude(b => b.Wall)
            .Where(a => a.ActivityId == activityId).ToListAsync(ct);
        var ascents = await db.GymAscents.IgnoreQueryFilters().Where(a => a.ActivityId == activityId).ToListAsync(ct);
        if (attempts.Any(a => !AtPlace(session, a.Boulder.Wall)) || ascents.Any(a => !AtPlace(session, a)))
        {
            throw new UserFacingException(HoldsMoreMessage);
        }

        var climbs = attempts.Select(a => new SessionClimb(a, null, PersonDay.InstantOf(a.Timestamp, a.TimeIsWallClock, zone)))
            .Concat(ascents.Select(a => new SessionClimb(null, a, a.LoggedAt)))
            .OrderBy(c => c.At)
            .ToList();
        return climbs.Any(c => c.At < session.StartedAt || c.At > session.EndedAt!.Value + Reach)
            ? throw new UserFacingException(HoldsMoreMessage)
            : climbs;
    }

    /// <summary>Refuses a new day on which a ticked boulder did not hang (a wall's: or was not yet made).</summary>
    /// <param name="db">The change's context.</param>
    /// <param name="session">The session.</param>
    /// <param name="climbs">Its climbs.</param>
    /// <param name="day">The new day.</param>
    /// <param name="end">The new end.</param>
    /// <param name="zone">The climber's zone.</param>
    /// <param name="ct">Cancels the check.</param>
    /// <returns>When it passed.</returns>
    public static async Task EnsureThereAsync(
        BlocwerkDbContext db, ClimbingSession session, IReadOnlyList<SessionClimb> climbs, DateOnly day, DateTimeOffset end, TimeZoneInfo zone, CancellationToken ct)
    {
        var ticked = climbs.Where(c => c.Attempt is not null).Select(c => c.Attempt!.BoulderId).Distinct().ToList();
        if (ticked.Count == 0)
        {
            return;
        }

        var boulders = db.Boulders.IgnoreQueryFilters().Where(b => ticked.Contains(b.Id));
        if (session.GymId is { } gymId)
        {
            var sections = db.Walls.IgnoreQueryFilters().Where(w => w.GymId == gymId && w.Kind == WallKind.Section).Select(w => w.Id);
            boulders = boulders.Where(b => sections.Contains(b.WallId));
        }
        else
        {
            boulders = boulders.Where(b => b.WallId == session.WallId && b.CreatedAt <= end);
        }

        var hung = (await GymDayRules.Hung(boulders, day, zone).Select(b => b.Id).ToListAsync(ct)).ToHashSet();
        var missing = climbs.Count(c => c.Attempt is { } a && !hung.Contains(a.BoulderId));
        if (missing > 0)
        {
            var on = day.ToString("ddd d MMM", CultureInfo.InvariantCulture);
            throw new UserFacingException(missing == 1
                ? $"1 of your climbs is on a boulder that was not there on {on}."
                : $"{missing} of your climbs are on boulders that were not there on {on}.");
        }
    }

    private static async Task<bool> HoldsOtherThingsAsync(BlocwerkDbContext db, Guid sessionId, Guid activityId, CancellationToken ct) =>
        await db.ClimbingSessions.IgnoreQueryFilters().AnyAsync(s => s.ActivityId == activityId && s.Id != sessionId, ct)
        || await db.HangboardSessions.IgnoreQueryFilters().AnyAsync(h => h.ActivityId == activityId, ct)
        || await db.PullupSessions.IgnoreQueryFilters().AnyAsync(p => p.ActivityId == activityId, ct)
        || await db.ExternalAscents.IgnoreQueryFilters().AnyAsync(e => e.ActivityId == activityId, ct);

    // A wall session holds ticks on its wall; a gym session ticks on its sections and climbs by grade there; no place, grades only.
    private static bool AtPlace(ClimbingSession session, Wall wall) =>
        session.WallId is { } wallId ? wall.Id == wallId
        : session.GymId is { } gymId && wall.Kind == WallKind.Section && wall.GymId == gymId;

    private static bool AtPlace(ClimbingSession session, GymAscent ascent) =>
        session.WallId is null && ascent.GymId == session.GymId;
}
