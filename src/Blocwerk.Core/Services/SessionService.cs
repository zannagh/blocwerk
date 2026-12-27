using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services.Sessions;
using Blocwerk.Core.Telemetry;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services;

public interface ISessionService
{
    /// <summary>
    /// Starts a session on the given wall, ending any session the user already had open. The wall
    /// must be one the user can see, or this throws.
    /// </summary>
    Task<ClimbingSession> StartSessionAsync(Guid wallId, Guid? clientRequestId = null);

    /// <summary>
    /// Starts a session in the given gym, ending any session the user already had open. A gym that does not exist or is
    /// hidden is "Gym not found". It closes like a wall session, by the climbs logged by grade in that gym.
    /// </summary>
    Task<ClimbingSession> StartGymSessionAsync(Guid gymId, Guid? clientRequestId = null);

    /// <summary>
    /// Starts a session in no place the app knows (no wall, no gym), ending any session the user already had open. It
    /// closes like any session, by the climbs logged by grade without a gym. A suspended caller is refused.
    /// </summary>
    Task<ClimbingSession> StartGradeSessionAsync(Guid? clientRequestId = null);

    /// <summary>
    /// Adds a session that is over: in the gym given ("Gym not found" for one that does not exist or is hidden) or in no
    /// place, from <paramref name="start"/> for <paramref name="minutes"/> (10 to 720), ending no later than five minutes
    /// from now. It enters the history as a session the climber ended does (<see cref="ClimbingSession.ActivityId"/> is
    /// set) and leaves a live session alone. The same <paramref name="clientRequestId"/> again answers the session it
    /// made. A suspended caller is refused.
    /// </summary>
    Task<ClimbingSession> AddPastSessionAsync(
        Guid? gymId, DateTimeOffset start, int minutes, Guid? clientRequestId = null, IReadOnlyList<PastSessionBoulder>? boulders = null);

    /// <summary>
    /// Adds a session that is over, like <see cref="AddPastSessionAsync"/>, and leaves it open for logging
    /// (<see cref="ClimbingSession.LoggingOpenedAt"/>): on the home wall given (one the caller is a member of), in the gym
    /// given, or in no place. An own session of the same place whose time overlaps is opened instead, one added afterwards
    /// widened to cover both. Refused while a live session runs and while another one is open for logging; while it is
    /// open, no live session starts. The same <paramref name="clientRequestId"/> again answers the session it made.
    /// </summary>
    Task<ClimbingSession> OpenPastSessionAsync(Guid? gymId, Guid? wallId, DateTimeOffset start, int minutes, Guid? clientRequestId = null);

    /// <summary>The user's session added afterwards that is open for logging, or null.</summary>
    Task<ClimbingSession?> GetLoggingSessionAsync();

    /// <summary>
    /// Finishes logging one of the user's sessions added afterwards and returns it; safe to repeat. Null for an unknown
    /// one, someone else's, and one that was live. Climbs that name it are still taken afterwards, inside its time.
    /// </summary>
    Task<ClimbingSession?> FinishLoggingAsync(Guid sessionId);

    /// <summary>
    /// The user's live session, or null when none is open. A session that has gone quiet is
    /// closed here rather than kept alive, so a forgotten session never lingers.
    /// </summary>
    Task<ClimbingSession?> GetActiveSessionAsync();

    /// <summary>Ends the user's live session, if any.</summary>
    Task EndSessionAsync();

    /// <summary>
    /// Ends one of the user's sessions and returns it with <see cref="ClimbingSession.ActivityId"/>, if it entered the
    /// history. Safe to repeat: a session already closed is returned as it is. Null for an unknown or someone else's,
    /// and for one that is not in <paramref name="gymId"/>: without a gym a session on a wall or in no place is found.
    /// </summary>
    Task<ClimbingSession?> FinishSessionAsync(Guid sessionId, Guid? gymId = null);

    /// <summary>Sets the project of one of the user's live wall sessions, replacing the last one; null clears it.</summary>
    Task<SessionEdit> SetProjectAsync(Guid sessionId, Guid? boulderId);

    /// <summary>
    /// "Still climbing": inactivity of one of the user's live sessions counts from now. Without <paramref name="gymId"/>
    /// a session on a wall or in no place is found, with it only a session in that gym.
    /// </summary>
    Task<SessionEdit> KeepSessionAsync(Guid sessionId, Guid? gymId = null);
}

/// <summary>Starts, changes and ends the climbing sessions of the acting user.</summary>
public partial class SessionService : ISessionService
{
    /// <summary>The refusal of a <c>clientRequestId</c> the caller already used for another session: in another place, or one added afterwards.</summary>
    public const string ReusedRequestIdMessage = "This clientRequestId was already used for another session.";

    private readonly IDbContextFactory<BlocwerkDbContext> _dbContextFactory;
    private readonly ICurrentUserService _currentUserService;
    private readonly ILogger<SessionService> _logger;
    private readonly IPushNotificationService? _pushNotificationService;
    private readonly TimeProvider _clock;
    private readonly ICallerSide? _side;

    public SessionService(
        IDbContextFactory<BlocwerkDbContext> dbContextFactory,
        ICurrentUserService currentUserService,
        ILogger<SessionService> logger,
        IPushNotificationService? pushNotificationService = null,
        TimeProvider? clock = null,
        ICallerSide? side = null)
    {
        _side = side;
        _clock = clock ?? TimeProvider.System;
        _dbContextFactory = dbContextFactory;
        _currentUserService = currentUserService;
        _logger = logger;
        _pushNotificationService = pushNotificationService;
    }

    public async Task<ClimbingSession> StartSessionAsync(Guid wallId, Guid? clientRequestId = null)
    {
        ClientRequestIds.EnsureValid(clientRequestId);
        using var op = BlocwerkMetrics.TimeOperation("Session.Start", wallId);
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = user.Id;

            // The query filter on Wall only returns walls the user is a member of, so a wall the user
            // cannot see comes back null and is rejected.
            var wallExists = await db.Walls.AnyAsync(w => w.Id == wallId);
            if (!wallExists)
            {
                _logger.LogWarning("Cannot start session: wall {WallId} not found for {UserId}", wallId, user.Id);
                throw new InvalidOperationException("Wall not found");
            }

            if (await ReplayedStartAsync(db, user.Id, clientRequestId, _clock.GetUtcNow()) is { } replayed)
            {
                // The same key for another wall is a client bug, not a replay.
                return replayed.WallId == wallId
                    ? replayed
                    : throw new ArgumentOutOfRangeException(nameof(clientRequestId), ReusedRequestIdMessage);
            }

            var session = await RetryOnConcurrentCloseAsync(user.Id, closing => ReplaceOpenSessionAsync(closing, user.Id, wallId, null, clientRequestId));

            await AnnounceStartAsync(session, wallId);
            await SessionDetails.PlaceAsync(db, session);
            await SessionDetails.FillAsync(db, session, _clock.GetUtcNow());
            return session;
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    public async Task<ClimbingSession?> GetActiveSessionAsync()
    {
        using var op = BlocwerkMetrics.TimeOperation("Session.GetActive");
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = user.Id;

            // Wall rows without their photo blobs, attached first so the session's Wall is fixed up by EF.
            await db.AttachVisibleWallsWithoutPhotosAsync();
            var session = await db.ClimbingSessions
                .Where(s => s.UserId == user.Id && s.EndedAt == null)
                .OrderByDescending(s => s.StartedAt)
                .FirstOrDefaultAsync();

            if (session == null)
            {
                return null;
            }

            session.GymName = session.GymId is { } gymId ? await db.Gyms.Where(g => g.Id == gymId).Select(g => g.Name).FirstOrDefaultAsync() : null;
            if (!await SessionClosing.CloseIfExpiredAsync(db, session, _clock.GetUtcNow()))
            {
                await SessionDetails.FillAsync(db, session, _clock.GetUtcNow());
                return session;
            }

            await SaveAutoCloseAsync(db, session);
            return null;
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    public async Task EndSessionAsync()
    {
        using var op = BlocwerkMetrics.TimeOperation("Session.End");
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            await RetryOnConcurrentCloseAsync(user.Id, async db =>
            {
                await CloseOpenSessionsAsync(db, user.Id);
                return await db.SaveChangesAsync();
            });

            _logger.LogInformation("Session ended for {UserId}", user.Id);
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    // After the commit: count it, log it and tell the wall's other members. The push is internally guarded, so a push
    // failure never surfaces here and can never break or block starting the session.
    private async Task AnnounceStartAsync(ClimbingSession session, Guid wallId)
    {
        BlocwerkMetrics.RecordSessionStarted(wallId);
        _logger.LogInformation("Session {SessionId} started on wall {WallId} by {UserId}", session.Id, wallId, session.UserId);
        if (_pushNotificationService is not null)
        {
            await _pushNotificationService.NotifySessionStartedAsync(wallId, session.UserId);
        }
    }

    // A replay of the caller's own earlier start returns that session as it is now, and closes nothing: a retried start
    // must not end the session it started.
    private static async Task<ClimbingSession?> ReplayedStartAsync(BlocwerkDbContext db, Guid userId, Guid? clientRequestId, DateTimeOffset now)
    {
        if (clientRequestId is not { } requestId
            || await db.ClimbingSessions.FirstOrDefaultAsync(c => c.UserId == userId && c.ClientRequestId == requestId) is not { } replayed)
        {
            return null;
        }

        // The key of a session added afterwards started nothing: a client bug, not a replay.
        if (replayed.AddedAfterwards)
        {
            throw new ArgumentOutOfRangeException(nameof(clientRequestId), ReusedRequestIdMessage);
        }

        await SessionDetails.PlaceAsync(db, replayed);
        await SessionDetails.FillAsync(db, replayed, now);
        return replayed;
    }

    private async Task<ClimbingSession> ReplaceOpenSessionAsync(BlocwerkDbContext db, Guid userId, Guid? wallId, Guid? gymId, Guid? clientRequestId)
    {
        await RefuseWhileLoggingAsync(db, userId);
        await CloseOpenSessionsAsync(db, userId);

        var session = new ClimbingSession
        {
            UserId = userId,
            WallId = wallId,
            GymId = gymId,
            StartedAt = _clock.GetUtcNow(),
            ClientRequestId = clientRequestId,
        };

        db.ClimbingSessions.Add(session);
        await db.SaveChangesAsync();
        return session;
    }

    // Closed by this read or by whoever got there first: either way no longer live.
    private async Task SaveAutoCloseAsync(BlocwerkDbContext db, ClimbingSession session)
    {
        try
        {
            await db.SaveChangesAsync();
            _logger.LogInformation("Auto-closed stale session {SessionId} for {UserId}", session.Id, session.UserId);
        }
        catch (DbUpdateConcurrencyException)
        {
            _logger.LogInformation("Session {SessionId} was closed concurrently", session.Id);
        }
    }
}
