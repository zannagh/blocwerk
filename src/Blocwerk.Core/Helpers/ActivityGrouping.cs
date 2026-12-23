using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Helpers;

/// <summary>
/// Groups logged events (attempts, hangboard/pull-up sessions) into <see cref="Activity"/> clusters.
/// Two consecutive events belong to the same activity when they are within <see cref="Gap"/> of each
/// other AND fall on the same calendar day; otherwise the later one starts a new activity. Live logging
/// (<see cref="ResolveActivityIdAsync"/>) goes by the person's day (<see cref="PersonDay"/>); the backfill of rows from
/// before there were activities goes by the UTC day.
/// </summary>
public static class ActivityGrouping
{
    /// <summary>The inactivity gap that separates one activity from the next.</summary>
    public static readonly TimeSpan Gap = TimeSpan.FromHours(4);

    /// <summary>
    /// Whether an event at <paramref name="current"/> starts a new activity relative to the previous
    /// event at <paramref name="previous"/> (both in ascending time order), by the UTC day. Pure — used by backfill.
    /// </summary>
    public static bool StartsNewActivity(DateTimeOffset previous, DateTimeOffset current) =>
        current - previous > Gap || previous.UtcDateTime.Date != current.UtcDateTime.Date;

    /// <summary>Whether an event at <paramref name="at"/> still belongs to <paramref name="activity"/>, by the person's day.</summary>
    /// <param name="activity">The activity.</param>
    /// <param name="at">When the event was.</param>
    /// <param name="zone">The person's zone.</param>
    /// <returns>False after more than <see cref="Gap"/>, and on another day.</returns>
    public static bool Continues(Activity activity, DateTimeOffset at, TimeZoneInfo zone) =>
        at - activity.LastEventAt <= Gap && PersonDay.Of(activity.LastEventAt, zone) == PersonDay.Of(at, zone);

    /// <summary>
    /// Finds the activity a new event at <paramref name="timestamp"/> belongs to — extending it in
    /// place — or adds a fresh one to <paramref name="db"/>, and returns its id. The caller is
    /// responsible for the surrounding <c>SaveChanges</c>; the new/updated Activity is tracked here.
    /// Robust to out-of-order arrivals (offline replay): matching is by time window, not just "latest".
    /// </summary>
    /// <param name="db">The context the event is saved with.</param>
    /// <param name="userId">Whose event it is.</param>
    /// <param name="timestamp">When it was.</param>
    /// <param name="wallId">The wall it was on, if any.</param>
    /// <param name="timeIsWallClock">
    /// Whether <paramref name="timestamp"/> is a picked clock time stored at offset zero (<see cref="Attempt.TimeIsWallClock"/>).
    /// The activity then gets the instant the person's clock showed it, to compare with taps.
    /// </param>
    public static async Task<Guid> ResolveActivityIdAsync(
        BlocwerkDbContext db, Guid userId, DateTimeOffset timestamp, Guid? wallId, bool timeIsWallClock = false)
    {
        var zone = await PersonDay.ZoneOfAsync(db, userId);
        if (timeIsWallClock)
        {
            timestamp = PersonDay.At(timestamp.DateTime, zone);
        }

        // Activities never span a calendar day (enforced below), so a candidate is same-day and its
        // [StartedAt, LastEventAt] window must come within Gap of the timestamp. Bounds are computed
        // here so the query has no per-row date arithmetic to translate.
        var day = PersonDay.Of(timestamp, zone);
        var dayStart = PersonDay.Start(day, zone);
        var dayEnd = PersonDay.End(day, zone);
        var lo = timestamp - Gap;
        var hi = timestamp + Gap;

        bool Matches(Activity a) => a.UserId == userId
            && a.StartedAt >= dayStart && a.StartedAt < dayEnd
            && a.StartedAt <= hi && a.LastEventAt >= lo;

        // Persisted candidates plus any added earlier in this same (unsaved) batch — a batch importer
        // (sync/backfill) adds several activities before saving, and a DB query wouldn't see those yet.
        var dbMatch = await db.Activities
            .Where(a => a.UserId == userId
                && a.StartedAt >= dayStart && a.StartedAt < dayEnd
                && a.StartedAt <= hi && a.LastEventAt >= lo)
            .OrderByDescending(a => a.LastEventAt)
            .FirstOrDefaultAsync();

        var localMatch = db.Activities.Local
            .Where(Matches)
            .OrderByDescending(a => a.LastEventAt)
            .FirstOrDefault();

        var match = localMatch is null || (dbMatch is not null && dbMatch.LastEventAt > localMatch.LastEventAt)
            ? dbMatch
            : localMatch;

        if (match != null)
        {
            if (timestamp > match.LastEventAt)
            {
                match.LastEventAt = timestamp;
            }

            if (timestamp < match.StartedAt)
            {
                match.StartedAt = timestamp;
            }

            if (match.WallId is null && wallId is not null)
            {
                match.WallId = wallId;
            }

            return match.Id;
        }

        var created = new Activity
        {
            UserId = userId,
            WallId = wallId,
            StartedAt = timestamp,
            LastEventAt = timestamp,
        };

        db.Activities.Add(created);
        return created.Id;
    }
}
