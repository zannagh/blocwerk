// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services.Health;

public sealed partial class HealthTimeService
{
    public async Task<HealthTimeOutcome> SetTimeAsync(Guid activityId, HealthTimeSubmission submission, CancellationToken ct = default)
    {
        if (submission.Effort is { } effort && !EffortScale.IsValid(effort))
        {
            return HealthTimeOutcome.OutOfRange;
        }

        var sent = submission with { Start = WholeSeconds(submission.Start), End = WholeSeconds(submission.End) };
        var (db, userId) = await OpenAsync();
        await using (db)
        {
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            var optedIn = await LockOptedInAsync(db, userId, ct);
            var activity = await db.Activities.AsNoTracking().FirstOrDefaultAsync(a => a.Id == activityId && a.UserId == userId, ct);
            if (activity is null)
            {
                return HealthTimeOutcome.NotFound;
            }

            if (!optedIn)
            {
                return HealthTimeOutcome.NotEnabled;
            }

            var outcome = await CheckAsync(db, activity, sent, ct) ?? await WriteAsync(db, activity, sent, ct);
            if (outcome == HealthTimeOutcome.Saved)
            {
                await transaction.CommitAsync(ct);
            }

            return outcome;
        }
    }

    public async Task<bool> ClearTimeAsync(Guid activityId, CancellationToken ct = default)
    {
        var (db, userId) = await OpenAsync();
        await using (db)
        {
            await using var transaction = await db.Database.BeginTransactionAsync(ct);
            await LockOptedInAsync(db, userId, ct);
            var own = db.Activities.Where(a => a.Id == activityId && a.UserId == userId);
            if (!await own.AnyAsync(ct))
            {
                return false;
            }

            await HealthDataRemoval.RemoveAsync(own, ct);
            await transaction.CommitAsync(ct);
            return true;
        }
    }

    /// <summary>Why the times cannot be written, Saved when they already are, or null to write them.</summary>
    private async Task<HealthTimeOutcome?> CheckAsync(BlocwerkDbContext db, Activity activity, HealthTimeSubmission sent, CancellationToken ct)
    {
        if (activity.DurationMinutes is not null)
        {
            return HealthTimeOutcome.TypedLength;
        }

        // A phone whose answer got lost sends again with the old revision.
        if (IsStored(activity, sent))
        {
            return HealthTimeOutcome.Saved;
        }

        if (!HealthTimeLimits.Allows(activity, sent.Start, sent.End, clock.GetUtcNow()))
        {
            return HealthTimeOutcome.OutOfRange;
        }

        if (activity.Revision != sent.Revision)
        {
            return HealthTimeOutcome.Stale;
        }

        // One workout on two activities would count its time twice.
        var taken = await db.Activities.AnyAsync(
            a => a.UserId == activity.UserId && a.Id != activity.Id && a.HealthStart < sent.End && a.HealthEnd > sent.Start,
            ct);
        return taken ? HealthTimeOutcome.Overlap : null;
    }

    // Conditional updates: a length typed or a rating given while this runs is never written over.
    private static async Task<HealthTimeOutcome> WriteAsync(BlocwerkDbContext db, Activity activity, HealthTimeSubmission sent, CancellationToken ct)
    {
        var own = db.Activities.Where(a => a.Id == activity.Id && a.UserId == activity.UserId);
        DateTimeOffset? start = sent.Start;
        DateTimeOffset? end = sent.End;
        var written = await own
            .Where(a => a.DurationMinutes == null && a.Revision == sent.Revision)
            .ExecuteUpdateAsync(
                s => s.SetProperty(a => a.HealthStart, start)
                    .SetProperty(a => a.HealthEnd, end)
                    .SetProperty(a => a.Revision, a => a.Revision + 1),
                ct);
        if (written == 0)
        {
            return HealthTimeOutcome.Stale;
        }

        ActivityEffortSource? source = sent.Effort is null ? null : ActivityEffortSource.Health;
        await own
            .Where(a => a.EffortSource == null || a.EffortSource == ActivityEffortSource.Health)
            .ExecuteUpdateAsync(s => s.SetProperty(a => a.Effort, sent.Effort).SetProperty(a => a.EffortSource, source), ct);
        return HealthTimeOutcome.Saved;
    }

    private static bool IsStored(Activity activity, HealthTimeSubmission sent) =>
        activity.HealthStart == sent.Start
        && activity.HealthEnd == sent.End
        && (activity.EffortSource == ActivityEffortSource.User || activity.Effort == sent.Effort);

    // UTC, as the database keeps it, and no finer than it can: a repeat must compare equal.
    private static DateTimeOffset WholeSeconds(DateTimeOffset time) =>
        DateTimeOffset.FromUnixTimeSeconds(time.ToUnixTimeSeconds());
}
