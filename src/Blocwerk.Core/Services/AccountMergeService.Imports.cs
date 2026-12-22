// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services;

/// <summary>
/// Imported climbs follow the merge: without this the source's removal would cascade them away. A climb both accounts
/// imported stays once, the target's. The source's connection to where they came from is left behind.
/// </summary>
public partial class AccountMergeService
{
    private static async Task MoveImportedClimbsAsync(BlocwerkDbContext db, Guid sourceUserId, Guid targetUserId)
    {
        await DropClimbsTheTargetHasAsync(db, sourceUserId, targetUserId);
        await db.ExternalAscents.Where(a => a.UserId == sourceUserId)
            .ExecuteUpdateAsync(s => s.SetProperty(a => a.UserId, targetUserId));

        await db.UserGradeMappings
            .Where(m => m.UserId == sourceUserId && !db.UserGradeMappings.Any(t => t.UserId == targetUserId && t.RawGradeKey == m.RawGradeKey))
            .ExecuteUpdateAsync(s => s.SetProperty(m => m.UserId, targetUserId));

        // "Deleted, do not import again" moves too, but never for a climb the merged account still has.
        await db.DeletedExternalAscents
            .Where(d => d.UserId == sourceUserId
                && !db.DeletedExternalAscents.Any(t => t.UserId == targetUserId && t.Source == d.Source && t.ExternalId == d.ExternalId))
            .ExecuteUpdateAsync(s => s.SetProperty(d => d.UserId, targetUserId));
        await db.DeletedExternalAscents
            .Where(d => d.UserId == targetUserId
                && db.ExternalAscents.Any(a => a.UserId == targetUserId && a.Source == d.Source && a.ExternalId == d.ExternalId))
            .ExecuteDeleteAsync();
    }

    private static async Task DropClimbsTheTargetHasAsync(BlocwerkDbContext db, Guid sourceUserId, Guid targetUserId)
    {
        var pairs = await (
            from own in db.ExternalAscents
            join kept in db.ExternalAscents on new { own.Source, own.ExternalId } equals new { kept.Source, kept.ExternalId }
            where own.UserId == sourceUserId && kept.UserId == targetUserId
            select new { Own = own, Kept = kept }).ToListAsync();
        if (pairs.Count == 0)
        {
            return;
        }

        foreach (var pair in pairs)
        {
            // A grade the person gave it in only one of the accounts is not lost.
            if (pair.Kept.MappedGrade is null && pair.Own.MappedGrade is not null)
            {
                pair.Kept.MappedGrade = pair.Own.MappedGrade;
                pair.Kept.NeedsGradeMapping = false;
            }

            db.ExternalAscents.Remove(pair.Own);
        }

        await db.SaveChangesAsync();
        await RemoveEmptiedActivitiesAsync(db, pairs.Select(p => p.Own.ActivityId).OfType<Guid>().Distinct().ToList());
    }

    /// <summary>
    /// The sessions that held only climbs the target has as well: they would show the same day twice, once empty. One the
    /// person timed or rated stays.
    /// </summary>
    private static async Task RemoveEmptiedActivitiesAsync(BlocwerkDbContext db, List<Guid> activityIds)
    {
        var emptied = await db.Activities
            .Where(x => activityIds.Contains(x.Id)
                && x.DurationMinutes == null && x.TimedStart == null && x.HealthStart == null && x.Effort == null && x.SessionRating == null
                && !db.Attempts.Any(a => a.ActivityId == x.Id)
                && !db.HangboardSessions.Any(h => h.ActivityId == x.Id)
                && !db.PullupSessions.Any(p => p.ActivityId == x.Id)
                && !db.ExternalAscents.Any(e => e.ActivityId == x.Id)
                && !db.GymAscents.Any(g => g.ActivityId == x.Id)
                && !db.ClimbingSessions.Any(c => c.ActivityId == x.Id))
            .ToListAsync();
        db.Activities.RemoveRange(emptied);
        await db.SaveChangesAsync();
    }
}
