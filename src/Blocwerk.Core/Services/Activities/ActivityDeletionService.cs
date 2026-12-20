// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Feed;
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
            await using var db = await dbContextFactory.CreateDbContextAsync(ct);
            db.CurrentUserId = user.Id;
            await using var transaction = await db.Database.BeginTransactionAsync(ct);

            // Takes the row first, so what is in the activity cannot change while it is collected.
            if (await LockOwnAsync(db, activityId, user.Id, ct) is not { } activity)
            {
                return false;
            }

            await RemoveAttemptsAsync(db, activityId, user.Id, ct);
            await RemoveTrainingAsync(db, activityId, user.Id, ct);
            await RemoveImportedAsync(db, activityId, user.Id, ct);
            db.Activities.Remove(activity);
            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);

            logger.LogInformation("Activity {ActivityId} deleted by {UserId}", activityId, user.Id);
            return true;
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    // FOR UPDATE, not a plain update's lock: only it makes a row that is being logged into this activity (which locks it
    // FOR KEY SHARE through the foreign key) either finish first, and be deleted here, or wait and then fail. Without it
    // such a row would be left detached. SQLite (tests) has one writer at a time and no such clause.
    private static async Task<Activity?> LockOwnAsync(BlocwerkDbContext db, Guid activityId, Guid userId, CancellationToken ct)
    {
        var own = db.Database.IsNpgsql()
            ? db.Activities.FromSqlInterpolated(
                $"SELECT * FROM \"Activities\" WHERE \"Id\" = {activityId} AND \"UserId\" = {userId} FOR UPDATE")
            : db.Activities.Where(a => a.Id == activityId && a.UserId == userId);
        return (await own.ToListAsync(ct)).SingleOrDefault();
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
        db.HangboardSessions.RemoveRange(
            await db.HangboardSessions.Where(h => h.ActivityId == activityId && h.UserId == userId).ToListAsync(ct));
        db.PullupSessions.RemoveRange(
            await db.PullupSessions.Where(p => p.ActivityId == activityId && p.UserId == userId).ToListAsync(ct));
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
}
