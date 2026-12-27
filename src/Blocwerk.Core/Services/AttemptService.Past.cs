// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Telemetry;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services;

/// <content>Climbs logged into a session added afterwards: they take its day, not today.</content>
public partial class AttemptService
{
    /// <summary>The refusal of a session that is not one of the caller's ended sessions.</summary>
    public const string PastSessionNotFoundMessage = "Past session not found.";

    /// <summary>The refusal of a boulder somewhere else than the past session, or that was not there on its day.</summary>
    public const string NotInPastSessionMessage = "This boulder was not where you climbed in that session.";

    // Tries of a climb into a past session that Postgres ended for a deadlock.
    private const int PastTries = 3;

    // Two climbs logged into one past session are never at the same instant: the later one sits this much after.
    private static readonly TimeSpan PastStep = TimeSpan.FromMilliseconds(1);

    // How far past its end the climbs stepped after each other can reach; later climbs of the same activity are not its.
    private static readonly TimeSpan PastReach = TimeSpan.FromMinutes(1);

    /// <inheritdoc />
    public async Task<Attempt> LogPastAttemptAsync(Guid boulderId, AttemptType type, Guid pastSessionId, Guid? clientRequestId = null, int? laps = null)
    {
        ClientRequestIds.EnsureValid(clientRequestId);
        if (laps is < 1 or > LapGrades.MaxLoggedLaps)
        {
            throw new ArgumentOutOfRangeException(nameof(laps), $"laps must be between 1 and {LapGrades.MaxLoggedLaps}.");
        }

        using var op = BlocwerkMetrics.TimeOperation("Attempt.LogPast");
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            for (var tried = 1; ; tried++)
            {
                try
                {
                    return await LogPastOnceAsync(user.Id, boulderId, type, pastSessionId, clientRequestId, laps);
                }
                catch (Exception ex) when (tried < PastTries && Deadlocks.IsDeadlock(ex))
                {
                    // A change of the session's day took the entries in the other order; ours was rolled back.
                    _logger.LogInformation("Attempt into past session {SessionId} met a deadlock, tried again", pastSessionId);
                }
            }
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    // One try in its own transaction: the session's entry is locked before the session is read again.
    private async Task<Attempt> LogPastOnceAsync(Guid userId, Guid boulderId, AttemptType type, Guid pastSessionId, Guid? clientRequestId, int? laps)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync();
        db.CurrentUserId = userId;
        var session = await db.ClimbingSessions
            .FirstOrDefaultAsync(s => s.Id == pastSessionId && s.UserId == userId && s.EndedAt != null)
            ?? throw new InvalidOperationException(PastSessionNotFoundMessage);
        if (clientRequestId is { } key && await db.Attempts.FirstOrDefaultAsync(a => a.UserId == userId && a.ClientRequestId == key) is { } replayed)
        {
            return replayed;
        }

        // The session's entry first, as changing the session's day does: a change in flight is waited for, and the
        // boulder and time below are taken from the session as it is now.
        await using var transaction = await db.Database.BeginTransactionAsync();
        if (session.ActivityId is { } activityId)
        {
            await ActivityLock.OwnAsync(db, activityId, userId);
            await db.Entry(session).ReloadAsync();

            // Linked to another entry meanwhile: that one is waited for too.
            if (session.ActivityId is { } now && now != activityId)
            {
                await ActivityLock.OwnAsync(db, now, userId);
                await db.Entry(session).ReloadAsync();
            }
        }

        var boulder = await PastBoulderAsync(db, session, boulderId, userId);
        var attempt = new Attempt
        {
            BoulderId = boulderId, UserId = userId, Type = type, ClientRequestId = clientRequestId, TimeIsWallClock = false,
            Laps = boulder.LapGrades is { Count: > 0 } && type >= AttemptType.Send ? laps : null,
            Timestamp = await PastTimeAsync(db, session, DateTimeOffset.UtcNow),
        };
        await PlaceInPastAsync(db, session, attempt, boulder);
        db.Attempts.Add(attempt);
        db.ActivityLog.Add(AttemptActivityEntries.For(attempt, boulder.WallId));
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        BlocwerkMetrics.RecordAttemptLogged(boulder.WallId);
        _logger.LogInformation("Attempt logged into past session {SessionId} on boulder {BoulderId} by {UserId}", session.Id, boulder.Id, userId);
        return attempt;
    }

    /// <inheritdoc />
    public async Task<bool> FitsPastSessionAsync(Guid boulderId, Guid pastSessionId)
    {
        var user = await _currentUserService.GetCurrentUserAsync();
        await using var db = await _dbContextFactory.CreateDbContextAsync();
        db.CurrentUserId = user.Id;
        var session = await db.ClimbingSessions.AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == pastSessionId && s.UserId == user.Id && s.EndedAt != null);
        if (session is null)
        {
            return false;
        }

        try
        {
            await PastBoulderAsync(db, session, boulderId, user.Id);
            return true;
        }
        catch (UserFacingException)
        {
            return false;
        }
    }

    // A boulder of the session's wall, or of its gym's sections, that was there on its day; drafts never.
    private static async Task<Boulder> PastBoulderAsync(BlocwerkDbContext db, ClimbingSession session, Guid boulderId, Guid userId)
    {
        if (session.GymId is null && session.WallId is null)
        {
            throw new UserFacingException(NotInPastSessionMessage);
        }

        var zone = await PersonDay.ZoneOfAsync(db, userId);
        var day = PersonDay.Of(session.StartedAt, zone);
        if (session.GymId is { } gymId)
        {
            // Opens the boulder's section for this context, or says why not.
            if (!await GymClimberAccess.OpenForBoulderAsync(db, boulderId, userId, SectionAccess.TakePart))
            {
                throw new InvalidOperationException(GymClimberAccess.NotNow);
            }

            var sections = db.Walls.Where(w => w.GymId == gymId && w.Kind == WallKind.Section).Select(w => w.Id);
            return await GymDayRules.Hung(db.Boulders.Where(b => b.Id == boulderId && sections.Contains(b.WallId)), day, zone).FirstOrDefaultAsync()
                ?? throw new UserFacingException(NotInPastSessionMessage);
        }

        var end = session.EndedAt!.Value;
        var onWall = db.Boulders.Where(b => b.Id == boulderId && b.WallId == session.WallId && db.Walls.Any(w => w.Id == b.WallId));
        return await GymDayRules.Hung(onWall, day, zone).FirstOrDefaultAsync(b => b.CreatedAt <= end)
            ?? throw new UserFacingException(NotInPastSessionMessage);
    }

    // The session's start plus the time since it was opened, held inside it, and after the last climb logged into it.
    private static async Task<DateTimeOffset> PastTimeAsync(BlocwerkDbContext db, ClimbingSession session, DateTimeOffset now)
    {
        var end = session.EndedAt!.Value;
        var since = session.LoggingOpenedAt is { } opened && now > opened ? now - opened : TimeSpan.Zero;
        var wanted = session.LoggingOpenedAt is null || session.StartedAt + since > end ? end : session.StartedAt + since;
        var reach = end + PastReach;
        var last = await db.Attempts
            .Where(a => a.UserId == session.UserId && a.Timestamp >= session.StartedAt && a.Timestamp <= reach
                && a.ActivityId != null && a.ActivityId == session.ActivityId)
            .OrderByDescending(a => a.Timestamp)
            .Select(a => (DateTimeOffset?)a.Timestamp)
            .FirstOrDefaultAsync();
        return last is { } before && before >= wanted ? before + PastStep : wanted;
    }

    // Into the session's activity, which reaches out to the climb; a session without one groups it as any climb.
    private static async Task PlaceInPastAsync(BlocwerkDbContext db, ClimbingSession session, Attempt attempt, Boulder boulder)
    {
        var activity = session.ActivityId is { } id ? await db.Activities.FirstOrDefaultAsync(a => a.Id == id) : null;
        if (activity is null)
        {
            attempt.ActivityId = await ActivityGrouping.ResolveActivityIdAsync(
                db, session.UserId, attempt.Timestamp, db.OpenSectionId == boulder.WallId ? null : boulder.WallId);
            return;
        }

        attempt.ActivityId = activity.Id;
        activity.StartedAt = attempt.Timestamp < activity.StartedAt ? attempt.Timestamp : activity.StartedAt;
        activity.LastEventAt = attempt.Timestamp > activity.LastEventAt ? attempt.Timestamp : activity.LastEventAt;
    }
}
