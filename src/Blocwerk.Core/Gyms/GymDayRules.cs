// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Gyms;

/// <summary>What hung on a day and what somebody logged then: one answer for the list that is read and the session that is saved.</summary>
internal static class GymDayRules
{
    // Taken down is out for everybody: nobody can log one. An archived one hung that day when it went on it or later.
    public static IQueryable<Boulder> Hung(IQueryable<Boulder> boulders, DateOnly day, TimeZoneInfo zone)
    {
        var start = PersonDay.Start(day, zone);
        return boulders.Where(b => !b.IsDraft && b.TakenDown == null && (b.SetOn == null || b.SetOn <= day)
            && (!b.IsArchived || b.ArchivedAt >= start));
    }

    /// <summary>The person's best result on each of these boulders on that day; none for one they did not log.</summary>
    public static async Task<Dictionary<Guid, AttemptType>> OwnBestAsync(
        BlocwerkDbContext db, Guid userId, IReadOnlyList<Guid> boulderIds, DateOnly day, TimeZoneInfo zone, CancellationToken ct)
    {
        // A day wider on both sides: a picked clock time is stored apart from its instant.
        var (from, to) = (PersonDay.Start(day, zone).AddDays(-1), PersonDay.End(day, zone).AddDays(1));
        var rows = await db.Attempts.IgnoreQueryFilters()
            .Where(a => a.UserId == userId && boulderIds.Contains(a.BoulderId) && a.Timestamp >= from && a.Timestamp < to)
            .Select(a => new { a.BoulderId, a.Type, a.Timestamp, a.TimeIsWallClock })
            .ToListAsync(ct);
        return rows
            .Where(a => PersonDay.Of(PersonDay.InstantOf(a.Timestamp, a.TimeIsWallClock, zone), zone) == day)
            .GroupBy(a => a.BoulderId)
            .ToDictionary(g => g.Key, g => g.Max(a => a.Type));
    }
}
