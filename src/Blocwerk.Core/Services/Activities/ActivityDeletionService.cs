// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Feed;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Telemetry;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services.Activities;

/// <summary>
/// The activity foreign keys only detach on delete, so every logged row is removed here, in one transaction. Rows go
/// through the change tracker, not bulk statements: that way boulder counts and the wall activity lists hear of it as
/// they do for a single deleted attempt, and the guest write guard sees each one.
/// </summary>
public sealed class ActivityDeletionService(
    IDbContextFactory<BlocwerkDbContext> dbContextFactory,
    ICurrentUserService currentUser,
    ILogger<ActivityDeletionService> logger,
    IKioskContext? kioskContext = null) : IActivityDeletionService
{
    public async Task<bool> DeleteAsync(Guid activityId, CancellationToken ct = default)
    {
        // A tablet acts for whoever picked their name; wiping a day of their history is not for it.
        if (kioskContext?.IsKiosk == true)
        {
            return false;
        }

        using var op = BlocwerkMetrics.TimeOperation("Activity.Delete");
        try
        {
            var user = await currentUser.GetCurrentUserAsync();
            return await ThrownAwayTraining.DeleteAsync(() => DeleteOnceAsync(activityId, user.Id, ct));
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    // By owner alone, also on walls the user can no longer see (left, removed): their log is theirs to delete.
    private static async Task RemoveAttemptsAsync(BlocwerkDbContext db, Guid activityId, Guid userId, CancellationToken ct)
    {
        var attempts = await db.Attempts.Where(a => a.ActivityId == activityId && a.UserId == userId).ToListAsync(ct);
        var ids = attempts.Select(a => a.Id).ToList();
        var entries = await db.ActivityLog.Where(e => e.AttemptId != null && ids.Contains(e.AttemptId.Value)).ToListAsync(ct);
        db.ActivityLog.RemoveRange(entries);
        db.Attempts.RemoveRange(attempts);
    }

    private static async Task RemoveTrainingAsync(BlocwerkDbContext db, Guid activityId, Guid userId, CancellationToken ct)
    {
        var hangboard = await db.HangboardSessions.Where(h => h.ActivityId == activityId && h.UserId == userId).ToListAsync(ct);
        var pullups = await db.PullupSessions.Where(p => p.ActivityId == activityId && p.UserId == userId).ToListAsync(ct);
        await ThrownAwayTraining.MarkAsync(
            db, userId, hangboard.Select(h => h.ClientRequestId).Concat(pullups.Select(p => p.ClientRequestId)), ct);
        db.HangboardSessions.RemoveRange(hangboard);
        db.PullupSessions.RemoveRange(pullups);
        db.ClimbingSessions.RemoveRange(
            await db.ClimbingSessions.Where(s => s.ActivityId == activityId && s.UserId == userId).ToListAsync(ct));
        db.GymAscents.RemoveRange(
            await db.GymAscents.Where(a => a.ActivityId == activityId && a.UserId == userId).ToListAsync(ct));
    }

    private static async Task RemoveImportedAsync(BlocwerkDbContext db, Guid activityId, Guid userId, CancellationToken ct)
    {
        var ascents = await db.ExternalAscents.Where(a => a.ActivityId == activityId && a.UserId == userId).ToListAsync(ct);
        if (ascents.Count == 0)
        {
            return;
        }

        db.ExternalAscents.RemoveRange(ascents);
        db.DeletedExternalAscents.AddRange(ascents.Select(a =>
            new DeletedExternalAscent { UserId = userId, Source = a.Source, ExternalId = a.ExternalId }));

        // Imported ascents have no feed mapper: the user's devices are told coarsely, as the import tells them.
        db.WallChanges.Add(FeedBulkRows.TicksResync(userId));
    }

    private async Task<bool> DeleteOnceAsync(Guid activityId, Guid userId, CancellationToken ct)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        db.CurrentUserId = userId;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        // Takes the row first, so what is in the activity cannot change while it is collected: a row logged meanwhile
        // is deleted here too, or fails, and is never left detached.
        if (await ActivityLock.OwnAsync(db, activityId, userId, ct) is not { } activity)
        {
            return false;
        }

        await RemoveAttemptsAsync(db, activityId, userId, ct);
        await RemoveTrainingAsync(db, activityId, userId, ct);
        await RemoveImportedAsync(db, activityId, userId, ct);
        db.Activities.Remove(activity);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        logger.LogInformation("Activity {ActivityId} deleted by {UserId}", activityId, userId);
        return true;
    }
}
