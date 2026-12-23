using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Telemetry;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services;

public interface ITrainingService
{
    Task<HangboardSession> SaveHangboardSessionAsync(int edgeSizeMm, double additionalWeightKg, TimeSpan duration, int sets, string? notes = null, Guid? clientRequestId = null);

    /// <summary>
    /// Adds a finished hang to its session, or starts one with it: also when that session is gone or, by the day and gap
    /// rule of <see cref="ActivityGrouping"/>, of another training.
    /// </summary>
    /// <param name="set">The hang. Sent again after a lost answer, it is not counted twice.</param>
    /// <returns>The session as saved; its <see cref="HangboardSession.ClientRequestId"/> is the key to go on with.</returns>
    Task<HangboardSession> AddHangboardSetAsync(HangboardSet set);

    /// <summary>The person's own session with this key, if a hang stopped at <paramref name="at"/> still belongs to it.</summary>
    /// <param name="key">The session's key.</param>
    /// <param name="at">Now.</param>
    /// <returns>Null for an unknown key, somebody else's, and one from another training.</returns>
    Task<HangboardSession?> FindHangboardSessionToContinueAsync(Guid key, DateTimeOffset at);

    /// <summary>Writes the edge and weight that hold for the whole session.</summary>
    /// <param name="key">The session's key.</param>
    /// <param name="edgeSizeMm">The edge.</param>
    /// <param name="additionalWeightKg">The added weight.</param>
    /// <returns>False when the session is gone.</returns>
    Task<bool> SetHangboardLoadAsync(Guid key, int edgeSizeMm, double additionalWeightKg);

    /// <summary>Deletes the person's own sessions with these keys; one that is gone already is no error.</summary>
    /// <param name="keys">The keys.</param>
    /// <returns>When they are gone.</returns>
    Task DiscardHangboardSessionsAsync(IReadOnlyCollection<Guid> keys);

    /// <summary>
    /// Saves a session as it stands under its key: the first time creates it, later ones write over it. The same state again,
    /// or an earlier one that arrives late, changes nothing.
    /// </summary>
    /// <param name="totals">All sets so far.</param>
    /// <returns>The session as saved; null when it was thrown away (<see cref="ThrowAwayHangboardAsync"/>).</returns>
    Task<HangboardSession?> SaveHangboardTotalsAsync(HangboardTotals totals);

    Task<PullupSession> SavePullupSessionAsync(int repetitions, double additionalWeightKg, int sets, string? notes = null, Guid? clientRequestId = null);

    /// <inheritdoc cref="SaveHangboardTotalsAsync"/>
    Task<PullupSession?> SavePullupTotalsAsync(PullupTotals totals);

    /// <summary>Deletes the person's own session with this key, and keeps a send that is still on its way from bringing it back.</summary>
    /// <param name="key">The session's key.</param>
    /// <returns>When it is gone; no error when there was none.</returns>
    Task ThrowAwayHangboardAsync(Guid key);

    /// <inheritdoc cref="ThrowAwayHangboardAsync"/>
    Task ThrowAwayPullupsAsync(Guid key);

    /// <summary>Deletes a session, and its activity when nothing else is in it.</summary>
    /// <param name="sessionId">The session.</param>
    /// <returns>When it is gone.</returns>
    Task DeleteHangboardSessionAsync(Guid sessionId);

    /// <summary>Adds a finished set of pull-ups, by the rules of <see cref="AddHangboardSetAsync"/>.</summary>
    /// <param name="set">The set.</param>
    /// <returns>The session as saved; its <see cref="PullupSession.ClientRequestId"/> is the key to go on with.</returns>
    Task<PullupSession> AddPullupSetAsync(PullupSet set);

    /// <inheritdoc cref="FindHangboardSessionToContinueAsync"/>
    Task<PullupSession?> FindPullupSessionToContinueAsync(Guid key, DateTimeOffset at);

    /// <summary>Writes the weight that holds for the whole session.</summary>
    /// <param name="key">The session's key.</param>
    /// <param name="additionalWeightKg">The added weight.</param>
    /// <returns>False when the session is gone.</returns>
    Task<bool> SetPullupLoadAsync(Guid key, double additionalWeightKg);

    /// <inheritdoc cref="DiscardHangboardSessionsAsync"/>
    Task DiscardPullupSessionsAsync(IReadOnlyCollection<Guid> keys);

    /// <inheritdoc cref="DeleteHangboardSessionAsync"/>
    Task DeletePullupSessionAsync(Guid sessionId);
}

/// <summary>Saves and deletes a person's hangboard and pull-up training.</summary>
public partial class TrainingService : ITrainingService
{
    private readonly IDbContextFactory<BlocwerkDbContext> _dbContextFactory;
    private readonly ICurrentUserService _currentUserService;
    private readonly ILogger<TrainingService> _logger;

    public TrainingService(IDbContextFactory<BlocwerkDbContext> dbContextFactory, ICurrentUserService currentUserService, ILogger<TrainingService> logger)
    {
        _dbContextFactory = dbContextFactory;
        _currentUserService = currentUserService;
        _logger = logger;
    }

    public async Task<HangboardSession> SaveHangboardSessionAsync(
        int edgeSizeMm,
        double additionalWeightKg,
        TimeSpan duration,
        int sets,
        string? notes = null,
        Guid? clientRequestId = null)
    {
        ClientRequestIds.EnsureValid(clientRequestId);
        using var op = BlocwerkMetrics.TimeOperation("Training.SaveHangboard");
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync();

            // A replay of the caller's own earlier save returns that row.
            if (clientRequestId is { } requestId
                && await db.HangboardSessions.FirstOrDefaultAsync(t => t.UserId == user.Id && t.ClientRequestId == requestId) is { } replayed)
            {
                return replayed;
            }

            var session = new HangboardSession
            {
                UserId = user.Id,
                EdgeSizeMm = edgeSizeMm,
                AdditionalWeightKg = additionalWeightKg,
                Duration = duration,
                Sets = sets,
                Notes = notes,
                ClientRequestId = clientRequestId,
            };

            session.ActivityId = await ActivityGrouping.ResolveActivityIdAsync(db, user.Id, session.Timestamp, null);

            db.HangboardSessions.Add(session);
            await db.SaveChangesAsync();
            _logger.LogInformation("Hangboard session {SessionId} saved for {UserId}", session.Id, user.Id);
            return session;
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    public async Task<PullupSession> SavePullupSessionAsync(
        int repetitions,
        double additionalWeightKg,
        int sets,
        string? notes = null,
        Guid? clientRequestId = null)
    {
        ClientRequestIds.EnsureValid(clientRequestId);
        using var op = BlocwerkMetrics.TimeOperation("Training.SavePullup");
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync();

            // A replay of the caller's own earlier save returns that row.
            if (clientRequestId is { } requestId
                && await db.PullupSessions.FirstOrDefaultAsync(t => t.UserId == user.Id && t.ClientRequestId == requestId) is { } replayed)
            {
                return replayed;
            }

            var session = new PullupSession
            {
                UserId = user.Id,
                Repetitions = repetitions,
                AdditionalWeightKg = additionalWeightKg,
                Sets = sets,
                Notes = notes,
                ClientRequestId = clientRequestId,
            };

            session.ActivityId = await ActivityGrouping.ResolveActivityIdAsync(db, user.Id, session.Timestamp, null);

            db.PullupSessions.Add(session);
            await db.SaveChangesAsync();
            _logger.LogInformation("Pullup session {SessionId} saved for {UserId}", session.Id, user.Id);
            return session;
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    public async Task DeleteHangboardSessionAsync(Guid sessionId)
    {
        using var op = BlocwerkMetrics.TimeOperation("Training.DeleteHangboard");
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            if (!await RemoveSessionAsync<HangboardSession>(user.Id, sessionId))
            {
                _logger.LogWarning("Hangboard session {SessionId} not found while deleting for {UserId}", sessionId, user.Id);
                throw new InvalidOperationException("Session not found");
            }
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    public async Task DeletePullupSessionAsync(Guid sessionId)
    {
        using var op = BlocwerkMetrics.TimeOperation("Training.DeletePullup");
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            if (!await RemoveSessionAsync<PullupSession>(user.Id, sessionId))
            {
                _logger.LogWarning("Pullup session {SessionId} not found while deleting for {UserId}", sessionId, user.Id);
                throw new InvalidOperationException("Session not found");
            }
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }
}
