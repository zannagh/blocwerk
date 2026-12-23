// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Telemetry;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services;

/// <summary>A hangboard session that is saved set by set, so that a restart or a closed page loses none.</summary>
public partial class TrainingService
{
    /// <inheritdoc/>
    public async Task<HangboardSession> AddHangboardSetAsync(HangboardSet set)
    {
        ClientRequestIds.EnsureValid(set.Key);
        ClientRequestIds.EnsureValid(set.FreshKey);
        using var op = BlocwerkMetrics.TimeOperation("Training.AddHangboardSet");
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();

            // As Postgres keeps it: a set sent again is known by the summed time.
            var whole = set with { Duration = new TimeSpan(set.Duration.Ticks - (set.Duration.Ticks % TimeSpan.TicksPerMicrosecond)) };
            try
            {
                return await SaveSetAsync(user.Id, whole);
            }
            catch (DbUpdateException ex)
            {
                // Another request created the session under this key first: now it is there to add to.
                _logger.LogInformation(ex, "Hangboard set of {UserId} tried again", user.Id);
                return await SaveSetAsync(user.Id, whole);
            }
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    /// <inheritdoc/>
    public async Task<HangboardSession?> FindHangboardSessionToContinueAsync(Guid key, DateTimeOffset at)
    {
        var user = await _currentUserService.GetCurrentUserAsync();
        await using var db = await _dbContextFactory.CreateDbContextAsync();
        var session = await db.HangboardSessions.AsNoTracking().Include(h => h.Activity)
            .FirstOrDefaultAsync(h => h.UserId == user.Id && h.ClientRequestId == key);
        return session?.Activity is { } activity && ActivityGrouping.Continues(activity, at, await PersonDay.ZoneOfAsync(db, user.Id))
            ? session
            : null;
    }

    /// <inheritdoc/>
    public async Task<bool> SetHangboardLoadAsync(Guid key, int edgeSizeMm, double additionalWeightKg)
    {
        var user = await _currentUserService.GetCurrentUserAsync();
        await using var db = await _dbContextFactory.CreateDbContextAsync();
        if (await db.HangboardSessions.FirstOrDefaultAsync(h => h.UserId == user.Id && h.ClientRequestId == key) is not { } session)
        {
            return false;
        }

        session.EdgeSizeMm = edgeSizeMm;
        session.AdditionalWeightKg = additionalWeightKg;
        await db.SaveChangesAsync();
        return true;
    }

    /// <inheritdoc/>
    public async Task DiscardHangboardSessionsAsync(IReadOnlyCollection<Guid> keys)
    {
        using var op = BlocwerkMetrics.TimeOperation("Training.DiscardHangboard");
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            var ids = await db.HangboardSessions
                .Where(h => h.UserId == user.Id && h.ClientRequestId != null && keys.Contains(h.ClientRequestId.Value))
                .Select(h => h.Id).ToListAsync();
            foreach (var id in ids)
            {
                await RemoveHangboardAsync(user.Id, id);
            }
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    private static async Task<HangboardSession?> ExtendAsync(
        BlocwerkDbContext db, Guid userId, Guid key, HangboardSet set, int setsBefore, TimeSpan durationBefore)
    {
        var activityId = await db.HangboardSessions
            .Where(h => h.UserId == userId && h.ClientRequestId == key).Select(h => h.ActivityId).FirstOrDefaultAsync();
        if (activityId is null || await ActivityLock.OwnAsync(db, activityId.Value, userId) is not { } activity)
        {
            return null;
        }

        // Read only now, under the lock: two pages that save at once would otherwise both add to the same count.
        var session = await db.HangboardSessions
            .FirstOrDefaultAsync(h => h.UserId == userId && h.ClientRequestId == key && h.ActivityId == activityId);
        if (session is null || (session.Sets == setsBefore + 1 && session.Duration == durationBefore + set.Duration))
        {
            return session; // Gone, or this very set is in already and only the answer was lost.
        }

        if (!ActivityGrouping.Continues(activity, set.At, await PersonDay.ZoneOfAsync(db, userId)))
        {
            return null;
        }

        session.Sets++;
        session.Duration += set.Duration;
        session.EdgeSizeMm = set.EdgeSizeMm;
        session.AdditionalWeightKg = set.AdditionalWeightKg;
        if (set.At > activity.LastEventAt)
        {
            activity.LastEventAt = set.At;
        }

        return session;
    }

    private static async Task<HangboardSession> StartAsync(BlocwerkDbContext db, Guid userId, HangboardSet set)
    {
        var first = set.SetsBefore == 0
            && !await db.HangboardSessions.AnyAsync(h => h.UserId == userId && h.ClientRequestId == set.Key);
        var session = new HangboardSession
        {
            UserId = userId,
            EdgeSizeMm = set.EdgeSizeMm,
            AdditionalWeightKg = set.AdditionalWeightKg,
            Duration = set.Duration,
            Sets = 1,
            Timestamp = set.At,
            ClientRequestId = first ? set.Key : set.FreshKey,
        };
        session.ActivityId = await ActivityGrouping.ResolveActivityIdAsync(db, userId, set.At, null);
        db.HangboardSessions.Add(session);
        return session;
    }

    private async Task<HangboardSession> SaveSetAsync(Guid userId, HangboardSet set)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync();
        await using var transaction = await db.Database.BeginTransactionAsync();
        var session = await ExtendAsync(db, userId, set.Key, set, set.SetsBefore, set.DurationBefore)
            ?? await ExtendAsync(db, userId, set.FreshKey, set, 0, TimeSpan.Zero)
            ?? await StartAsync(db, userId, set);
        await db.SaveChangesAsync();
        await transaction.CommitAsync();
        _logger.LogInformation("Hangboard session {SessionId} of {UserId} has {Sets} sets", session.Id, userId, session.Sets);
        return session;
    }

    /// <summary>Removes the session, and its activity when nothing else is in it.</summary>
    private async Task<bool> RemoveHangboardAsync(Guid userId, Guid sessionId)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync();
        await using var transaction = await db.Database.BeginTransactionAsync();
        var own = db.HangboardSessions.Where(h => h.Id == sessionId && h.UserId == userId);
        var activityId = await own.Select(h => h.ActivityId).FirstOrDefaultAsync();
        if (activityId is { } locked)
        {
            await ActivityLock.OwnAsync(db, locked, userId);
        }

        if (await own.FirstOrDefaultAsync() is not { } session)
        {
            return false;
        }

        db.HangboardSessions.Remove(session);
        await db.SaveChangesAsync();
        if (activityId is { } emptied)
        {
            await EmptiedActivities.RemoveAsync(db, [emptied]);
        }

        await transaction.CommitAsync();
        _logger.LogInformation("Hangboard session {SessionId} deleted for {UserId}", sessionId, userId);
        return true;
    }
}
