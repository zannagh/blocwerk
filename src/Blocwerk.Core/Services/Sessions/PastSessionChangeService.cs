// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Telemetry;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services.Sessions;

/// <summary>
/// One transaction per change. The session's entry is taken first (as moving a climb does), so a climb logged into it
/// meanwhile waits or comes first; a lost save, a deadlock with such a climb, or an entry that changed between reading
/// and locking is tried again.
/// </summary>
public sealed partial class PastSessionChangeService(
    IDbContextFactory<BlocwerkDbContext> contexts,
    ICurrentUserService currentUser,
    ILogger<PastSessionChangeService> logger,
    TimeProvider? clock = null,
    IKioskContext? kiosk = null) : IPastSessionChangeService
{
    /// <summary>The refusal of a session that was recorded live.</summary>
    public const string RecordedMessage = "Only a session added afterwards can change its day or length.";

    /// <summary>The refusal of a session whose entry has its times from Apple Health.</summary>
    public const string HealthMessage = "This session's times come from Apple Health.";

    private const int Tries = 3;

    // Climbs held at a shorter end keep their order, this far apart.
    private static readonly TimeSpan Step = TimeSpan.FromMilliseconds(1);

    /// <inheritdoc />
    public async Task<PastSessionChanged?> ChangeAsync(Guid sessionId, DateTimeOffset start, int minutes, CancellationToken ct = default)
    {
        KioskGuard.EnsureNotKiosk(kiosk, "Changing a session");
        using var op = BlocwerkMetrics.TimeOperation("Session.ChangePast");
        try
        {
            var user = await currentUser.GetCurrentUserAsync();
            Exception? lost = null;
            for (var tried = 1; tried <= Tries; tried++)
            {
                try
                {
                    if (await ChangeOnceAsync(user.Id, sessionId, start, minutes, ct) is (true, var changed))
                    {
                        return changed;
                    }
                }
                catch (Exception ex) when (ex is DbUpdateConcurrencyException || Deadlocks.IsDeadlock(ex))
                {
                    // A lost save, or a tick into the session that took the entries in the other order: tried again.
                    lost = ex;
                }
            }

            throw new PastSessionConflictException(lost);
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    // Not done when the session's entry changed between reading and locking: tried again.
    private async Task<(bool Done, PastSessionChanged? Changed)> ChangeOnceAsync(
        Guid userId, Guid sessionId, DateTimeOffset start, int minutes, CancellationToken ct)
    {
        var now = (clock ?? TimeProvider.System).GetUtcNow();
        await using var db = await contexts.CreateDbContextAsync(ct);
        db.CurrentUserId = userId;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (await db.ClimbingSessions.FirstOrDefaultAsync(s => s.Id == sessionId && s.UserId == userId && s.EndedAt != null, ct) is not { } session)
        {
            return (true, null);
        }

        var activityId = session.ActivityId;
        var activity = activityId is { } id ? await ActivityLock.OwnAsync(db, id, userId, ct) : null;
        await db.Entry(session).ReloadAsync(ct);
        if (session.ActivityId != activityId || (activityId is not null && activity is null))
        {
            return (false, null);
        }

        var from = SessionService.PastFrom(start, minutes, now);
        var (oldStart, oldEnd) = (session.StartedAt, session.EndedAt!.Value);
        var zone = await PersonDay.ZoneOfAsync(db, userId);
        var climbs = await CheckAsync(db, session, activity, from, from.AddMinutes(minutes), zone, ct);
        var moves = Shift(climbs, from - oldStart, from.AddMinutes(minutes));
        var held = moves.Count(m => m.Held);
        (session.StartedAt, session.EndedAt) = (from, from.AddMinutes(minutes));
        Follow(activity, session, moves, minutes);
        await SaveAsync(db, userId, moves, ct);
        await transaction.CommitAsync(ct);

        logger.LogInformation("Past session {SessionId} of {UserId} moved, {Held} climbs held at its end", session.Id, userId, held);
        await SessionDetails.PlaceAsync(db, session, ct);
        await SessionDetails.FillAsync(db, session, now, ct);
        var message = PastSessionChangeMessage.For(from, session.EndedAt.Value, held, zone, now);
        return (true, new PastSessionChanged(session, oldStart, (int)Math.Round((oldEnd - oldStart).TotalMinutes), held, message));
    }

    // Everything that refuses the change, before anything moves; the climbs that move with the session.
    private static async Task<List<SessionClimb>> CheckAsync(
        BlocwerkDbContext db, ClimbingSession session, Activity? activity, DateTimeOffset from, DateTimeOffset to, TimeZoneInfo zone, CancellationToken ct)
    {
        if (!session.AddedAfterwards)
        {
            throw new UserFacingException(RecordedMessage);
        }

        if (activity?.HealthStart is not null)
        {
            throw new UserFacingException(HealthMessage);
        }

        var climbs = activity is null ? [] : await PastSessionContents.ReadAsync(db, session, activity.Id, zone, ct);
        await RefuseOverlapAsync(db, session, from, to, ct);
        await PastSessionContents.EnsureThereAsync(db, session, climbs, PersonDay.Of(from, zone), to, zone, ct);
        return climbs;
    }

    // Each climb keeps its distance from the start; one after the new end sits at it, a step after the one before.
    private static List<ClimbMove> Shift(List<SessionClimb> climbs, TimeSpan by, DateTimeOffset end)
    {
        var (moves, last) = (new List<ClimbMove>(climbs.Count), DateTimeOffset.MinValue);
        foreach (var climb in climbs)
        {
            var at = climb.At + by;
            var held = at > end;
            if (held)
            {
                at = last >= end ? last + Step : end;
            }

            moves.Add(new ClimbMove(climb, at, held));
            last = at;
        }

        return moves;
    }

    // The entry holds only this session: its times are the session's, its typed length the new one.
    private static void Follow(Activity? activity, ClimbingSession session, List<ClimbMove> moves, int minutes)
    {
        if (activity is null)
        {
            return;
        }

        var (from, to) = (session.StartedAt, session.EndedAt!.Value);
        var last = moves.Count == 0 ? to : moves.Max(m => m.At);
        (activity.StartedAt, activity.LastEventAt) = (from, last > to ? last : to);
        if (activity.TimedStart is not null)
        {
            (activity.TimedStart, activity.TimedEnd) = (from, to);
        }

        activity.DurationMinutes = activity.DurationMinutes is null ? null : minutes;
    }
}
