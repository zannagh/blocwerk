// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services.Sessions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using static Blocwerk.Core.Tests.LogMoveKit;

namespace Blocwerk.Core.Tests;

/// <summary>A session added afterwards on the home wall, from <see cref="LogMoveKit.Day"/> for two hours, with ticks in it.</summary>
internal static class PastChangeKit
{
    /// <summary>Three days before the session, at 10:00 UTC: where it is moved to.</summary>
    public static readonly DateTimeOffset To = new(Day.UtcDateTime.Date.AddDays(-3).AddHours(10), TimeSpan.Zero);

    public static PastSessionChangeService Changes(WallTestHarness h, User who, IDbContextFactory<BlocwerkDbContext>? contexts = null) =>
        new(contexts ?? h.DbContextFactory, MeProfileControllerTests.RealCurrentUser(h, who), NullLogger<PastSessionChangeService>.Instance);

    /// <summary>The session with a tick at each of <paramref name="minutesIn"/> after its start, oldest first.</summary>
    public static async Task<(ClimbingSession Session, List<Attempt> Ticks)> PastAsync(WallTestHarness h, Guid boulderId, params int[] minutesIn)
    {
        var session = await SessionAsync(h, Day, TimeSpan.FromHours(2), addedAfterwards: true);
        await using var db = h.CreateContext();
        var ticks = minutesIn.Select(m => new Attempt
        {
            UserId = h.Owner.Id, BoulderId = boulderId, ActivityId = session.ActivityId, Type = AttemptType.Send,
            Timestamp = Day.AddMinutes(m), TimeIsWallClock = false,
        }).ToList();
        db.Attempts.AddRange(ticks);
        await db.SaveChangesAsync();
        return (session, ticks);
    }

    /// <summary>Adds <paramref name="row"/> to the database.</summary>
    public static async Task AddAsync(WallTestHarness h, object row)
    {
        await using var db = h.CreateContext();
        db.Add(row);
        await db.SaveChangesAsync();
    }

    public static async Task<ClimbingSession> StoredAsync(WallTestHarness h, Guid sessionId)
    {
        await using var db = h.CreateContext();
        return await db.ClimbingSessions.IgnoreQueryFilters().AsNoTracking().SingleAsync(s => s.Id == sessionId);
    }

    public static async Task<List<DateTimeOffset>> TickTimesAsync(WallTestHarness h, Guid activityId)
    {
        await using var db = h.CreateContext();
        return (await db.Attempts.AsNoTracking().Where(a => a.ActivityId == activityId).Select(a => a.Timestamp).ToListAsync())
            .OrderBy(t => t).ToList();
    }
}
