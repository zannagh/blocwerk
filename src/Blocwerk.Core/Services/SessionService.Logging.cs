// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Services.Sessions;
using Blocwerk.Core.Telemetry;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services;

/// <content>
/// A session added afterwards that stays open for logging: climbs that name it take its day and place until the climber
/// finishes logging it. One per person, never live, never announced.
/// </content>
public partial class SessionService
{
    /// <summary>The refusal of opening a past session while a live one runs.</summary>
    public const string LiveRunningMessage = "You are climbing right now. End this session first, then log the past one.";

    /// <summary>The refusal of a past session named with both a wall and a gym.</summary>
    public const string OnePlaceMessage = "A past session is on a wall or in a gym, not both.";

    /// <summary>The refusal of a wall the caller is no member of, or that is a gym's section.</summary>
    public const string PastWallMessage = "Wall not found";

    /// <summary>
    /// The refusal of a start, or of a second past session, while one is open for logging. It says where to finish it:
    /// an older app knows no past session open for logging.
    /// </summary>
    public static string StillLoggingMessage(DateOnly day) =>
        $"You are still logging {day.ToString("dddd d MMMM", CultureInfo.InvariantCulture)}. Finish it on the website or in the newest app first.";

    /// <inheritdoc />
    public async Task<ClimbingSession> OpenPastSessionAsync(
        Guid? gymId, Guid? wallId, DateTimeOffset start, int minutes, Guid? clientRequestId = null)
    {
        ClientRequestIds.EnsureValid(clientRequestId);
        if (gymId is not null && wallId is not null)
        {
            throw new UserFacingException(OnePlaceMessage);
        }

        using var op = BlocwerkMetrics.TimeOperation("Session.OpenPast");
        try
        {
            var user = await ActiveCallerAsync();
            var now = _clock.GetUtcNow();
            var from = PastFrom(start, minutes, now);
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = user.Id;
            var session = await ReplayedOpenAsync(db, user.Id, gymId, wallId, clientRequestId)
                ?? await OpenAsync(db, new ClimbingSession
                {
                    UserId = user.Id, GymId = gymId, WallId = wallId, StartedAt = from, EndedAt = from.AddMinutes(minutes),
                    AddedAfterwards = true, EndedFrom = _side?.Side, ClientRequestId = clientRequestId, LoggingOpenedAt = now,
                }, DateOnly.FromDateTime(start.DateTime), now);
            await SessionDetails.PlaceAsync(db, session);
            await SessionDetails.FillAsync(db, session, now);
            return session;
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    /// <inheritdoc />
    public async Task<ClimbingSession?> GetLoggingSessionAsync()
    {
        var user = await _currentUserService.GetCurrentUserAsync();
        await using var db = await _dbContextFactory.CreateDbContextAsync();
        db.CurrentUserId = user.Id;
        var session = await db.ClimbingSessions.FirstOrDefaultAsync(s => s.UserId == user.Id && s.LoggingOpenedAt != null);
        if (session is not null)
        {
            await SessionDetails.PlaceAsync(db, session);
            await SessionDetails.FillAsync(db, session, _clock.GetUtcNow());
        }

        return session;
    }

    /// <inheritdoc />
    public async Task<ClimbingSession?> FinishLoggingAsync(Guid sessionId)
    {
        var user = await _currentUserService.GetCurrentUserAsync();
        await using var db = await _dbContextFactory.CreateDbContextAsync();
        db.CurrentUserId = user.Id;
        var session = await db.ClimbingSessions.FirstOrDefaultAsync(s => s.Id == sessionId && s.UserId == user.Id && s.EndedAt != null
            && (s.AddedAfterwards || s.LoggingOpenedAt != null));
        if (session is null)
        {
            return null;
        }

        if (session.LoggingOpenedAt is not null)
        {
            session.LoggingOpenedAt = null;
            await db.SaveChangesAsync();
            _logger.LogInformation("Logging of past session {SessionId} finished by {UserId}", session.Id, user.Id);
        }

        await SessionDetails.PlaceAsync(db, session);
        await SessionDetails.FillAsync(db, session, _clock.GetUtcNow());
        return session;
    }

    // Refuses a live start while a past session is open for logging, with the day it is for.
    private static async Task RefuseWhileLoggingAsync(BlocwerkDbContext db, Guid userId)
    {
        if (await db.ClimbingSessions.FirstOrDefaultAsync(s => s.UserId == userId && s.LoggingOpenedAt != null) is { } logging)
        {
            throw new UserFacingException(StillLoggingMessage(await DayOfAsync(db, logging)));
        }
    }

    private static async Task<DateOnly> DayOfAsync(BlocwerkDbContext db, ClimbingSession session) =>
        PersonDay.Of(session.StartedAt, await PersonDay.ZoneOfAsync(db, session.UserId));

    // The caller's own earlier send of this request: answered as it is now, opened or finished.
    private static async Task<ClimbingSession?> ReplayedOpenAsync(BlocwerkDbContext db, Guid userId, Guid? gymId, Guid? wallId, Guid? clientRequestId)
    {
        var replayed = await ReplayedPastAsync(db, userId, gymId, clientRequestId);
        return replayed is null || replayed.WallId == wallId
            ? replayed
            : throw new ArgumentOutOfRangeException(nameof(clientRequestId), ReusedRequestIdMessage);
    }

    private async Task<ClimbingSession> OpenAsync(BlocwerkDbContext db, ClimbingSession wanted, DateOnly day, DateTimeOffset now)
    {
        if (wanted.WallId is { } wallId && !await db.Walls.AnyAsync(w => w.Id == wallId && w.Kind == WallKind.Board))
        {
            throw new InvalidOperationException(PastWallMessage);
        }

        foreach (var live in await db.ClimbingSessions.Where(s => s.UserId == wanted.UserId && s.EndedAt == null).ToListAsync())
        {
            if (!await SessionClosing.CloseIfExpiredAsync(db, live, now))
            {
                throw new UserFacingException(LiveRunningMessage);
            }
        }

        await RefuseWhileLoggingAsync(db, wanted.UserId);
        try
        {
            return await OverlappingAsync(db, wanted) is { } same
                ? await JoinAsync(db, same, wanted, now)
                : await SavePastAsync(db, wanted, day, []);
        }
        catch (DbUpdateException ex)
        {
            // The other of two devices opened one first: its answer names that one.
            _logger.LogInformation(ex, "A past session of {UserId} was opened elsewhere at the same time", wanted.UserId);
            await using var again = await _dbContextFactory.CreateDbContextAsync();
            again.CurrentUserId = wanted.UserId;
            await RefuseWhileLoggingAsync(again, wanted.UserId);
            throw;
        }
    }

    // An own session of the same place whose time overlaps: opened again instead of a second one beside it.
    private static Task<ClimbingSession?> OverlappingAsync(BlocwerkDbContext db, ClimbingSession wanted) =>
        db.ClimbingSessions
            .Where(s => s.UserId == wanted.UserId && s.WallId == wanted.WallId && s.GymId == wanted.GymId && s.EndedAt != null
                && s.StartedAt < wanted.EndedAt && s.EndedAt > wanted.StartedAt)
            .OrderBy(s => s.StartedAt)
            .FirstOrDefaultAsync();

    // One added afterwards covers both from then on; a recorded one keeps its own times.
    private async Task<ClimbingSession> JoinAsync(BlocwerkDbContext db, ClimbingSession same, ClimbingSession wanted, DateTimeOffset now)
    {
        if (same.AddedAfterwards)
        {
            same.StartedAt = wanted.StartedAt < same.StartedAt ? wanted.StartedAt : same.StartedAt;
            same.EndedAt = wanted.EndedAt > same.EndedAt ? wanted.EndedAt : same.EndedAt;
        }

        if (same.ActivityId is { } activityId && await db.Activities.FirstOrDefaultAsync(a => a.Id == activityId) is { } activity)
        {
            SessionActivityLink.Extend(activity, same.StartedAt, same.EndedAt!.Value);
            activity.StartedAt = same.StartedAt < activity.StartedAt ? same.StartedAt : activity.StartedAt;
            activity.LastEventAt = same.EndedAt > activity.LastEventAt ? same.EndedAt.Value : activity.LastEventAt;
        }
        else if (same.ActivityId is null && !same.AutoClosed)
        {
            await SessionActivityLink.ApplyAsync(db, same, same.EndedAt!.Value, CancellationToken.None);
        }

        same.LoggingOpenedAt = now;
        await db.SaveChangesAsync();
        _logger.LogInformation("Past session {SessionId} opened again for logging by {UserId}", same.Id, same.UserId);
        return same;
    }
}
