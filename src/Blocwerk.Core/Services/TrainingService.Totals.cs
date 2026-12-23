// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Telemetry;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services;

/// <summary>Sessions a client keeps itself and saves as they stand, after every set.</summary>
public partial class TrainingService
{
    /// <summary>The kind of the receipt a thrown away key leaves; swept with the other receipts after 30 days.</summary>
    private const string ThrownAwayKind = "training-thrown-away";

    /// <inheritdoc/>
    public Task<HangboardSession?> SaveHangboardTotalsAsync(HangboardTotals totals) =>
        SaveTotalsAsync("Training.SaveHangboardTotals", totals);

    /// <inheritdoc/>
    public Task<PullupSession?> SavePullupTotalsAsync(PullupTotals totals) =>
        SaveTotalsAsync("Training.SavePullupTotals", totals);

    /// <inheritdoc/>
    public Task ThrowAwayHangboardAsync(Guid key) => ThrowAwayAsync<HangboardSession>("Training.ThrowAwayHangboard", key);

    /// <inheritdoc/>
    public Task ThrowAwayPullupsAsync(Guid key) => ThrowAwayAsync<PullupSession>("Training.ThrowAwayPullups", key);

    private static Task<bool> IsThrownAwayAsync(BlocwerkDbContext db, Guid userId, Guid key) =>
        db.DeviceWriteReceipts.AnyAsync(r => r.UserId == userId && r.ClientRequestId == key && r.Kind == ThrownAwayKind);

    private static async Task<TSession?> OverwriteAsync<TSession>(BlocwerkDbContext db, Guid userId, TrainingTotals<TSession> totals)
        where TSession : class, ITrainingSession, new()
    {
        var own = db.Set<TSession>().Where(s => s.UserId == userId && s.ClientRequestId == totals.Key);
        var activityId = await own.Select(s => s.ActivityId).FirstOrDefaultAsync();
        var activity = activityId is { } id ? await ActivityLock.OwnAsync(db, id, userId) : null;

        // Read only now, under the lock: a deletion may have come first, or a later state of the session.
        if (await own.FirstOrDefaultAsync() is not { } session)
        {
            return null;
        }

        if (totals.Revision <= session.Revision)
        {
            return session;
        }

        totals.WriteTo(session);
        if (activity is not null)
        {
            await MoveOnAsync(db, activity, totals.LastSetAt);
        }

        return session;
    }

    private static async Task<TSession> CreateAsync<TSession>(BlocwerkDbContext db, Guid userId, TrainingTotals<TSession> totals)
        where TSession : class, ITrainingSession, new()
    {
        var session = new TSession { UserId = userId, Timestamp = totals.StartedAt, ClientRequestId = totals.Key };
        totals.WriteTo(session);
        var activityId = await ActivityGrouping.ResolveActivityIdAsync(db, userId, totals.StartedAt, null);
        session.ActivityId = activityId;
        await MoveOnAsync(db, db.Activities.Local.Single(a => a.Id == activityId), totals.LastSetAt);
        db.Set<TSession>().Add(session);
        return session;
    }

    // The key alone says which session a set belongs to; one after midnight or a long break only leaves the activity's end alone.
    private static async Task MoveOnAsync(BlocwerkDbContext db, Activity activity, DateTimeOffset at)
    {
        if (at > activity.LastEventAt && ActivityGrouping.Continues(activity, at, await PersonDay.ZoneOfAsync(db, activity.UserId)))
        {
            activity.LastEventAt = at;
        }
    }

    private async Task<TSession?> SaveTotalsAsync<TSession>(string operation, TrainingTotals<TSession> totals)
        where TSession : class, ITrainingSession, new()
    {
        ClientRequestIds.EnsureValid(totals.Key);
        using var op = BlocwerkMetrics.TimeOperation(operation);
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            try
            {
                return await SaveTotalsOnceAsync(user.Id, totals);
            }
            catch (DbUpdateException ex)
            {
                // Another request created the session under this key first: now it is there to write to.
                _logger.LogInformation(ex, "{Kind} totals of {UserId} tried again", typeof(TSession).Name, user.Id);
                return await SaveTotalsOnceAsync(user.Id, totals);
            }
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    private async Task<TSession?> SaveTotalsOnceAsync<TSession>(Guid userId, TrainingTotals<TSession> totals)
        where TSession : class, ITrainingSession, new()
    {
        // A phone's clock may run ahead; nothing was finished later than now.
        var now = DateTimeOffset.UtcNow;
        var last = totals.LastSetAt > now ? now : totals.LastSetAt.ToUniversalTime();
        var first = totals.StartedAt > last ? last : totals.StartedAt.ToUniversalTime();
        totals = totals with { StartedAt = first, LastSetAt = last };

        await using var db = await _dbContextFactory.CreateDbContextAsync();
        if (await IsThrownAwayAsync(db, userId, totals.Key))
        {
            return null;
        }

        await using var transaction = await db.Database.BeginTransactionAsync();
        var session = await OverwriteAsync(db, userId, totals) ?? await CreateAsync(db, userId, totals);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();

        // Thrown away while this was being saved: that looked for a session before this one was there to be found.
        if (await IsThrownAwayAsync(db, userId, totals.Key))
        {
            await RemoveSessionAsync<TSession>(userId, session.Id);
            return null;
        }

        _logger.LogInformation("{Kind} {SessionId} of {UserId} has {Sets} sets", typeof(TSession).Name, session.Id, userId, session.Sets);
        return session;
    }

    private async Task ThrowAwayAsync<TSession>(string operation, Guid key)
        where TSession : class, ITrainingSession
    {
        ClientRequestIds.EnsureValid(key);
        var user = await _currentUserService.GetCurrentUserAsync();
        await using (var db = await _dbContextFactory.CreateDbContextAsync())
        {
            db.DeviceWriteReceipts.Add(new DeviceWriteReceipt { UserId = user.Id, ClientRequestId = key, Kind = ThrownAwayKind, SubjectId = key });
            try
            {
                await db.SaveChangesAsync();
            }
            catch (DbUpdateException ex) when (DatabaseErrors.IsUniqueViolation(ex))
            {
                // Thrown away already.
            }
        }

        // Only after the receipt: a save that slips in between finds it.
        await DiscardAsync<TSession>(operation, [key]);
    }
}
