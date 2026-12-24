// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Telemetry;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services;

/// <summary>Sessions that are saved set by set, so that a restart or a closed page loses none.</summary>
public partial class TrainingService
{
    /// <inheritdoc/>
    public Task<HangboardSession> AddHangboardSetAsync(HangboardSet set) =>
        AddSetAsync("Training.AddHangboardSet", set with
        {
            // As Postgres keeps it: a set sent again is known by the summed time.
            Duration = new TimeSpan(set.Duration.Ticks - (set.Duration.Ticks % TimeSpan.TicksPerMicrosecond)),
        });

    /// <inheritdoc/>
    public Task<PullupSession> AddPullupSetAsync(PullupSet set) => AddSetAsync("Training.AddPullupSet", set);

    /// <inheritdoc/>
    public Task<HangboardSession?> FindHangboardSessionToContinueAsync(Guid key, DateTimeOffset at) =>
        FindToContinueAsync<HangboardSession>(key, at);

    /// <inheritdoc/>
    public Task<PullupSession?> FindPullupSessionToContinueAsync(Guid key, DateTimeOffset at) =>
        FindToContinueAsync<PullupSession>(key, at);

    /// <inheritdoc/>
    public Task<bool> SetHangboardLoadAsync(Guid key, int edgeSizeMm, double additionalWeightKg) =>
        SetLoadAsync<HangboardSession>(key, session =>
        {
            session.EdgeSizeMm = edgeSizeMm;
            session.AdditionalWeightKg = additionalWeightKg;
        });

    /// <inheritdoc/>
    public Task<bool> SetPullupLoadAsync(Guid key, double additionalWeightKg) =>
        SetLoadAsync<PullupSession>(key, session => session.AdditionalWeightKg = additionalWeightKg);

    /// <inheritdoc/>
    public Task DiscardHangboardSessionsAsync(IReadOnlyCollection<Guid> keys) =>
        DiscardAsync<HangboardSession>("Training.DiscardHangboard", keys);

    /// <inheritdoc/>
    public Task DiscardPullupSessionsAsync(IReadOnlyCollection<Guid> keys) =>
        DiscardAsync<PullupSession>("Training.DiscardPullup", keys);

    private async Task<TSession> AddSetAsync<TSession>(string operation, TrainingSet<TSession> set)
        where TSession : class, ITrainingSession, new()
    {
        ClientRequestIds.EnsureValid(set.Key);
        ClientRequestIds.EnsureValid(set.FreshKey);
        using var op = BlocwerkMetrics.TimeOperation(operation);
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            try
            {
                return await SaveSetAsync(user.Id, set);
            }
            catch (DbUpdateException ex)
            {
                // Another request created the session under this key first: now it is there to add to.
                _logger.LogInformation(ex, "{Kind} set of {UserId} tried again", typeof(TSession).Name, user.Id);
                return await SaveSetAsync(user.Id, set with { SentBefore = true });
            }
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    private async Task<TSession?> FindToContinueAsync<TSession>(Guid key, DateTimeOffset at)
        where TSession : class, ITrainingSession
    {
        var user = await _currentUserService.GetCurrentUserAsync();
        await using var db = await _dbContextFactory.CreateDbContextAsync();
        var session = await db.Set<TSession>().AsNoTracking().Include(nameof(ITrainingSession.Activity))
            .FirstOrDefaultAsync(h => h.UserId == user.Id && h.ClientRequestId == key);
        return session?.Activity is { } activity && ActivityGrouping.Continues(activity, at, await PersonDay.ZoneOfAsync(db, user.Id))
            ? session
            : null;
    }

    private async Task<bool> SetLoadAsync<TSession>(Guid key, Action<TSession> write)
        where TSession : class, ITrainingSession
    {
        var user = await _currentUserService.GetCurrentUserAsync();
        await using var db = await _dbContextFactory.CreateDbContextAsync();
        if (await db.Set<TSession>().FirstOrDefaultAsync(h => h.UserId == user.Id && h.ClientRequestId == key) is not { } session)
        {
            return false;
        }

        write(session);
        await db.SaveChangesAsync();
        return true;
    }

    private async Task DiscardAsync<TSession>(string operation, IReadOnlyCollection<Guid> keys)
        where TSession : class, ITrainingSession
    {
        using var op = BlocwerkMetrics.TimeOperation(operation);
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            var ids = await db.Set<TSession>()
                .Where(h => h.UserId == user.Id && h.ClientRequestId != null && keys.Contains(h.ClientRequestId.Value))
                .Select(h => h.Id).ToListAsync();
            foreach (var id in ids)
            {
                await RemoveSessionAsync<TSession>(user.Id, id);
            }
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    // Known: whether there was a session under the key when this looked.
    private static async Task<(TSession? Session, bool Known)> ExtendAsync<TSession>(
        BlocwerkDbContext db, Guid userId, Guid key, TrainingSet<TSession> set, int setsBefore, long amountBefore)
        where TSession : class, ITrainingSession, new()
    {
        var found = await db.Set<TSession>()
            .Where(h => h.UserId == userId && h.ClientRequestId == key).Select(h => new { h.ActivityId }).FirstOrDefaultAsync();
        if (found?.ActivityId is not { } activityId || await ActivityLock.OwnAsync(db, activityId, userId) is not { } activity)
        {
            return (null, found is not null);
        }

        // Read only now, under the lock: two pages that save at once would otherwise both add to the same count.
        var session = await db.Set<TSession>()
            .FirstOrDefaultAsync(h => h.UserId == userId && h.ClientRequestId == key && h.ActivityId == activityId);
        if (session is null || set.IsIn(session, setsBefore, amountBefore))
        {
            return (session, true); // Gone, or this very set is in already and only the answer was lost.
        }

        if (!ActivityGrouping.Continues(activity, set.At, await PersonDay.ZoneOfAsync(db, userId)))
        {
            return (null, true);
        }

        set.AddTo(session);
        if (set.At > activity.LastEventAt)
        {
            activity.LastEventAt = set.At;
        }

        return (session, true);
    }

    private static async Task<TSession> StartAsync<TSession>(BlocwerkDbContext db, Guid userId, TrainingSet<TSession> set, Guid key)
        where TSession : class, ITrainingSession, new()
    {
        var session = new TSession
        {
            UserId = userId,
            Sets = 0,
            Timestamp = set.At,
            ClientRequestId = key,
        };
        set.AddTo(session);
        session.ActivityId = await ActivityGrouping.ResolveActivityIdAsync(db, userId, set.At, null);
        db.Set<TSession>().Add(session);
        return session;
    }

    private async Task<TSession> SaveSetAsync<TSession>(Guid userId, TrainingSet<TSession> set)
        where TSession : class, ITrainingSession, new()
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync();
        await using var transaction = await db.Database.BeginTransactionAsync();
        var (session, known) = await ExtendAsync(db, userId, set.Key, set, set.SetsBefore, set.AmountBefore);
        session ??= (await ExtendAsync(db, userId, set.FreshKey, set, 0, 0)).Session;

        // Not asked again whether the key is taken: a session that came under it since is this very set, sent twice at once, and
        // not an older one. The unique index refuses the second, and the next try finds the first.
        session ??= await StartAsync(db, userId, set, set.SetsBefore == 0 && !known ? set.Key : set.FreshKey);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        _logger.LogInformation("{Kind} {SessionId} of {UserId} has {Sets} sets", typeof(TSession).Name, session.Id, userId, session.Sets);
        return session;
    }

    /// <summary>Removes the session, and its activity when nothing else is in it. Its key stays marked.</summary>
    private Task<bool> RemoveSessionAsync<TSession>(Guid userId, Guid sessionId)
        where TSession : class, ITrainingSession =>
        ThrownAwayTraining.DeleteAsync(() => RemoveSessionOnceAsync<TSession>(userId, sessionId));

    private async Task<bool> RemoveSessionOnceAsync<TSession>(Guid userId, Guid sessionId)
        where TSession : class, ITrainingSession
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync();
        await using var transaction = await db.Database.BeginTransactionAsync();
        var own = db.Set<TSession>().Where(h => h.Id == sessionId && h.UserId == userId);
        var activityId = await own.Select(h => h.ActivityId).FirstOrDefaultAsync();
        if (activityId is { } locked)
        {
            await ActivityLock.OwnAsync(db, locked, userId);
        }

        if (await own.FirstOrDefaultAsync() is not { } session)
        {
            return false;
        }

        await ThrownAwayTraining.MarkAsync(db, userId, [session.ClientRequestId]);
        db.Set<TSession>().Remove(session);
        await db.SaveChangesAsync();
        if (activityId is { } emptied)
        {
            await EmptiedActivities.RemoveAsync(db, [emptied]);
        }

        await transaction.CommitAsync();
        _logger.LogInformation("{Kind} {SessionId} deleted for {UserId}", typeof(TSession).Name, sessionId, userId);
        return true;
    }
}
