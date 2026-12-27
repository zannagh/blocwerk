// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Services.Sessions;
using Blocwerk.Core.Telemetry;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services;

/// <content>Sessions by grade: a live one in no place, and one added afterwards.</content>
public partial class SessionService
{
    /// <summary>The longest session that can be added afterwards, in minutes; the shortest is <see cref="SessionClosing.MinimumLength"/>.</summary>
    public const int LongestPastMinutes = 720;

    /// <summary>The refusal of a past session shorter than 10 minutes or longer than <see cref="LongestPastMinutes"/>.</summary>
    public const string PastLengthMessage = "minutes must be between 10 and 720.";

    /// <summary>The refusal of a past session that ends later than <see cref="PastEndSlack"/> from now.</summary>
    public const string PastEndMessage = "A past session must not end in the future.";

    /// <summary>The refusal of a past session that starts before <see cref="EarliestPast"/>.</summary>
    public const string PastStartMessage = "A past session must not start before the year 2000.";

    /// <summary>How far ahead of the server's clock a past session may end: a phone's clock is never exact.</summary>
    public static readonly TimeSpan PastEndSlack = TimeSpan.FromMinutes(5);

    /// <summary>The earliest start of a past session: an older one is a typo, and the climber's activity years would run from it.</summary>
    public static readonly DateTimeOffset EarliestPast = new(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);

    public async Task<ClimbingSession> StartGradeSessionAsync(Guid? clientRequestId = null)
    {
        ClientRequestIds.EnsureValid(clientRequestId);
        using var op = BlocwerkMetrics.TimeOperation("Session.StartByGrade");
        try
        {
            var user = await ActiveCallerAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = user.Id;

            if (await ReplayedStartAsync(db, user.Id, clientRequestId, _clock.GetUtcNow()) is { } replayed)
            {
                return replayed is { WallId: null, GymId: null }
                    ? replayed
                    : throw new ArgumentOutOfRangeException(nameof(clientRequestId), ReusedRequestIdMessage);
            }

            var session = await RetryOnConcurrentCloseAsync(user.Id, closing => ReplaceOpenSessionAsync(closing, user.Id, null, null, clientRequestId));
            _logger.LogInformation("Session {SessionId} started in no place by {UserId}", session.Id, user.Id);
            await SessionDetails.FillAsync(db, session, _clock.GetUtcNow());
            return session;
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    public async Task<ClimbingSession> AddPastSessionAsync(
        Guid? gymId, DateTimeOffset start, int minutes, Guid? clientRequestId = null, IReadOnlyList<PastSessionBoulder>? boulders = null)
    {
        ClientRequestIds.EnsureValid(clientRequestId);
        using var op = BlocwerkMetrics.TimeOperation("Session.AddPast");
        try
        {
            var user = await ActiveCallerAsync();
            var now = _clock.GetUtcNow();
            var from = PastFrom(start, minutes, now);
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = user.Id;
            var session = await ReplayedPastAsync(db, user.Id, gymId, clientRequestId)
                ?? await SavePastAsync(db, new ClimbingSession
                {
                    UserId = user.Id, GymId = gymId, StartedAt = from, EndedAt = from.AddMinutes(minutes), AddedAfterwards = true, EndedFrom = _side?.Side,
                    ClientRequestId = clientRequestId,
                }, DateOnly.FromDateTime(start.DateTime), boulders ?? []);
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

    // The start of a session added afterwards as an instant, whatever offset it was sent with; refused when it or its
    // length is out of bounds.
    internal static DateTimeOffset PastFrom(DateTimeOffset start, int minutes, DateTimeOffset now)
    {
        if (minutes < SessionClosing.MinimumLength.TotalMinutes || minutes > LongestPastMinutes)
        {
            throw new UserFacingException(PastLengthMessage);
        }

        var from = start.ToUniversalTime();
        if (from < EarliestPast)
        {
            throw new UserFacingException(PastStartMessage);
        }

        // The start first: near the end of the calendar the minutes cannot be added.
        return from > now || from.AddMinutes(minutes) > now + PastEndSlack ? throw new UserFacingException(PastEndMessage) : from;
    }

    // Ended from the start, and in the history as a session the climber ended: its activity gets its times.
    // With boulders it is one transaction: the session first, then their logs, a section at a time.
    private async Task<ClimbingSession> SavePastAsync(
        BlocwerkDbContext db, ClimbingSession session, DateOnly day, IReadOnlyList<PastSessionBoulder> boulders)
    {
        // Nobody adds one to a hidden gym, its maintainers included: it takes no climbs either.
        if (session.GymId is { } gymId && !await db.Gyms.AnyAsync(g => g.Id == gymId && !g.IsHidden))
        {
            throw new InvalidOperationException(GymService.NotFoundMessage);
        }

        var picks = await PicksAsync(db, session, day, boulders);
        await using var transaction = picks.Count > 0 ? await db.Database.BeginTransactionAsync() : null;
        db.ClimbingSessions.Add(session);
        await SessionActivityLink.ApplyAsync(db, session, session.EndedAt!.Value, CancellationToken.None);
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException) when (session.ClientRequestId is not null)
        {
            // Two sends of one request at once: the unique key let the other one in, and this one answers its session.
            if (transaction is not null)
            {
                await transaction.RollbackAsync();
            }

            await using var again = await _dbContextFactory.CreateDbContextAsync();
            again.CurrentUserId = session.UserId;
            if (await ReplayedPastAsync(again, session.UserId, session.GymId, session.ClientRequestId) is not { } first)
            {
                throw;
            }

            return first;
        }

        if (transaction is not null)
        {
            // Outside the catch above: a failure of the logs is not one of the session's key.
            var sections = await LogPicksAsync(db, session, day, picks);
            await transaction.CommitAsync();
            sections.ForEach(BlocwerkMetrics.RecordAttemptLogged);
        }

        _logger.LogInformation("Past session {SessionId} added by {UserId}", session.Id, session.UserId);
        return session;
    }

    // The caller's own earlier send of this request, first: a retry answers its session also once the gym was hidden.
    private static async Task<ClimbingSession?> ReplayedPastAsync(BlocwerkDbContext db, Guid userId, Guid? gymId, Guid? clientRequestId)
    {
        if (clientRequestId is not { } key
            || await db.ClimbingSessions.FirstOrDefaultAsync(s => s.UserId == userId && s.ClientRequestId == key) is not { } replayed)
        {
            return null;
        }

        // The key of a live start, or of a past session somewhere else, is a client bug, not a replay.
        return replayed.AddedAfterwards && replayed.GymId == gymId
            ? replayed
            : throw new ArgumentOutOfRangeException(nameof(clientRequestId), ReusedRequestIdMessage);
    }

    // Signed out, suspended or deleted: refused before anything is read.
    private async Task<User> ActiveCallerAsync()
    {
        var user = await _currentUserService.GetCurrentUserAsync();
        return user.IsSuspended || user.DeletedAt is not null
            ? throw new UnauthorizedAccessException("This account can't log sessions.")
            : user;
    }
}
