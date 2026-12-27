// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Cryptography;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Telemetry;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services.Sessions;

/// <summary>
/// Starts a session with the first climb somebody logs on a day of theirs (<see cref="PersonDay"/>), on that climb's wall
/// (in the gym, for a climb in one of its sections, so climbing on in the next section belongs to the same session), and
/// again after one that day was forgotten (closed as quiet): an evening visit after an unended morning one gets its own.
/// Not within <see cref="ActivityGrouping.Gap"/> after one ended on purpose, so that one stays ended, past midnight and
/// when the person's zone changes too; later the same day the next climb starts a new one. A session ended on purpose
/// that was shorter than <see cref="SessionClosing.MinimumLength"/> and has nothing logged in it any more (a trial tick,
/// deleted) holds nothing back, nor does one added afterwards, which was never live. Never for a climb logged afterwards,
/// and never on a kiosk tablet. Quiet: the wall's members are only told about sessions
/// somebody started.
/// </summary>
public sealed class SessionAutoStart(
    IDbContextFactory<BlocwerkDbContext> contexts,
    ILogger<SessionAutoStart> logger,
    IKioskContext? kiosk = null,
    TimeProvider? clock = null)
{
    /// <summary>A climb older than this was logged afterwards and says nothing about climbing now.</summary>
    public static readonly TimeSpan Recent = TimeSpan.FromMinutes(15);

    /// <summary>Never throws: the climb is already saved, and it counts without a session.</summary>
    public async Task OnLoggedAsync(Guid userId, Guid wallId, DateTimeOffset loggedAt)
    {
        var now = (clock ?? TimeProvider.System).GetUtcNow();
        if (kiosk is { IsKiosk: true } || now - loggedAt > Recent || loggedAt - now > Recent)
        {
            return;
        }

        try
        {
            await StartAsync(userId, wallId, loggedAt < now ? loggedAt : now, now);
        }
        catch (DbUpdateException ex)
        {
            // Also the other one of two devices logging at once: the day's key is unique, so only one start is saved.
            logger.LogInformation(ex, "No session was started for a climb of {UserId}", userId);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Starting a session for a climb of {UserId} failed", userId);
        }
    }

    private async Task StartAsync(Guid userId, Guid wallId, DateTimeOffset from, DateTimeOffset now)
    {
        await using var db = await contexts.CreateDbContextAsync();
        db.CurrentUserId = userId;

        var open = await db.ClimbingSessions.Where(s => s.UserId == userId && s.EndedAt == null).ToListAsync();
        foreach (var session in open)
        {
            if (!await SessionClosing.CloseIfExpiredAsync(db, session, now))
            {
                return;
            }
        }

        // A past session open for logging is finished first, by its climber: the climb stays a climb of today.
        if (await db.ClimbingSessions.AnyAsync(s => s.UserId == userId && s.LoggingOpenedAt != null))
        {
            return;
        }

        // Two devices have to agree on the day, and with it on the key below.
        var zone = await PersonDay.ZoneOfAsync(db, userId);
        var dayStart = PersonDay.Start(PersonDay.Of(now, zone), zone);
        var forgotten = open.Select(s => s.Id).ToList();
        var justEnded = now - ActivityGrouping.Gap;
        var recent = await db.ClimbingSessions
            .Where(s => s.UserId == userId && (s.StartedAt >= dayStart || s.EndedAt >= justEnded) && !s.AddedAfterwards)
            .ToListAsync();
        var start = !await HoldsBackAsync(db, recent.Where(s => !s.AutoClosed && !forgotten.Contains(s.Id)), justEnded, zone);
        if (start)
        {
            var gymId = await db.Walls.IgnoreQueryFilters().Where(w => w.Id == wallId && w.Kind == WallKind.Section).Select(w => w.GymId).FirstOrDefaultAsync();
            db.ClimbingSessions.Add(new ClimbingSession
            {
                UserId = userId,
                WallId = gymId is null ? wallId : null,
                GymId = gymId,
                StartedAt = from < dayStart ? dayStart : from,
                ClientRequestId = FreeDayKey(userId, dayStart, recent.Where(s => s.StartedAt >= dayStart).ToList()),
            });
        }

        await db.SaveChangesAsync();
        if (start)
        {
            BlocwerkMetrics.RecordSessionStarted(wallId);
        }
    }

    // An ended session holds the next start back for the gap after its end, unless it was a short one left empty.
    private static async Task<bool> HoldsBackAsync(
        BlocwerkDbContext db, IEnumerable<ClimbingSession> endedOnPurpose, DateTimeOffset justEnded, TimeZoneInfo zone)
    {
        foreach (var session in endedOnPurpose.Where(s => s.EndedAt >= justEnded))
        {
            var (from, to) = (session.StartedAt, session.EndedAt!.Value);
            if (to - from >= SessionClosing.MinimumLength
                || await HasTickAsync(db, session.UserId, from, to, zone)
                || await db.GymAscents.IgnoreQueryFilters().AnyAsync(a => a.UserId == session.UserId && a.LoggedAt >= from && a.LoggedAt <= to))
            {
                return true;
            }
        }

        return false;
    }

    // A picked clock time is stored at offset zero: it is read as the instant it names in the climber's zone, so the stored
    // value can lie up to a day off the window.
    private static async Task<bool> HasTickAsync(BlocwerkDbContext db, Guid userId, DateTimeOffset from, DateTimeOffset to, TimeZoneInfo zone)
    {
        var (early, late) = (from.AddDays(-1), to.AddDays(1));
        var near = await db.Attempts.IgnoreQueryFilters()
            .Where(a => a.UserId == userId && a.Timestamp >= early && a.Timestamp <= late)
            .Select(a => new { a.Timestamp, a.TimeIsWallClock })
            .ToListAsync();
        return near.Any(a => PersonDay.InstantOf(a.Timestamp, a.TimeIsWallClock, zone) is var at && at >= from && at <= to);
    }

    // The day's key for the next start: the number of sessions started that day, or the next one none of them holds when one
    // was deleted. Only the sessions this start read count: a session another device saved meanwhile is unknown here, so
    // both reach the same key and the unique index lets one of them in.
    private static Guid FreeDayKey(Guid userId, DateTimeOffset dayStart, List<ClimbingSession> startedThatDay)
    {
        var taken = startedThatDay.Select(s => s.ClientRequestId).ToHashSet();
        var startedBefore = startedThatDay.Count;
        var key = DayKey(userId, dayStart, startedBefore);
        while (taken.Contains(key))
        {
            key = DayKey(userId, dayStart, ++startedBefore);
        }

        return key;
    }

    // One replay key per user, day and number of sessions already started that day: the unique index then holds between
    // two devices too. The day's first keeps the key it always had.
    private static Guid DayKey(Guid userId, DateTimeOffset dayStart, int startedBefore)
    {
        Span<byte> source = stackalloc byte[28];
        userId.TryWriteBytes(source);
        BitConverter.TryWriteBytes(source[16..], dayStart.UtcTicks);
        BitConverter.TryWriteBytes(source[24..], startedBefore);
        return new Guid(SHA256.HashData(startedBefore == 0 ? source[..24] : source).AsSpan(0, 16));
    }
}
