// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Services.Activities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests;

/// <summary>A home wall with a boulder that has hung there for two months, and climbs put on it at given times.</summary>
internal static class LogMoveKit
{
    /// <summary>Ten days ago at 18:00 UTC: the day the climbs start on.</summary>
    public static readonly DateTimeOffset Day = new(DateTimeOffset.UtcNow.UtcDateTime.Date.AddDays(-10).AddHours(18), TimeSpan.Zero);

    public static LogMoveService Service(WallTestHarness h, User who, IDbContextFactory<BlocwerkDbContext>? contexts = null) =>
        new(contexts ?? h.DbContextFactory, MeProfileControllerTests.RealCurrentUser(h, who), NullLogger<LogMoveService>.Instance);

    public static async Task<Guid> BoulderAsync(WallTestHarness h)
    {
        var id = await ActivityDeletionScenario.BoulderAsync(h);
        await using var db = h.CreateContext();
        (await db.Boulders.SingleAsync(b => b.Id == id)).CreatedAt = DateTimeOffset.UtcNow.AddDays(-60);
        await db.SaveChangesAsync();
        return id;
    }

    /// <summary>A climb at <paramref name="at"/>, grouped into the day's activity as a tap would be.</summary>
    public static async Task<Attempt> TickAsync(WallTestHarness h, Guid boulderId, DateTimeOffset at, Guid? userId = null)
    {
        await using var db = h.CreateContext();
        var attempt = new Attempt { UserId = userId ?? h.Owner.Id, BoulderId = boulderId, Type = AttemptType.Send, Timestamp = at, TimeIsWallClock = false };
        attempt.ActivityId = await ActivityGrouping.ResolveActivityIdAsync(db, attempt.UserId, at, h.WallId);
        db.Attempts.Add(attempt);
        await db.SaveChangesAsync();
        return attempt;
    }

    /// <summary>An ended session at the wall around <paramref name="from"/>, with its activity.</summary>
    public static async Task<ClimbingSession> SessionAsync(WallTestHarness h, DateTimeOffset from, TimeSpan length, bool addedAfterwards)
    {
        await using var db = h.CreateContext();
        var activity = new Activity { UserId = h.Owner.Id, WallId = h.WallId, StartedAt = from, LastEventAt = from };
        var session = new ClimbingSession
        {
            UserId = h.Owner.Id, WallId = h.WallId, StartedAt = from, EndedAt = from + length, ActivityId = activity.Id, AddedAfterwards = addedAfterwards,
        };
        db.AddRange(activity, session);
        await db.SaveChangesAsync();
        return session;
    }

    public static async Task ChangeActivityAsync(WallTestHarness h, Guid activityId, Action<Activity> change)
    {
        await using var db = h.CreateContext();
        change(await db.Activities.SingleAsync(a => a.Id == activityId));
        await db.SaveChangesAsync();
    }

    public static async Task<Attempt> AttemptAsync(WallTestHarness h, Guid id)
    {
        await using var db = h.CreateContext();
        return await db.Attempts.AsNoTracking().SingleAsync(a => a.Id == id);
    }

    public static async Task<Activity?> ActivityAsync(WallTestHarness h, Guid id)
    {
        await using var db = h.CreateContext();
        return await db.Activities.AsNoTracking().SingleOrDefaultAsync(a => a.Id == id);
    }

    public static async Task<int> SessionCountAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        return await db.ClimbingSessions.CountAsync();
    }

    public static LogTime At(DateTimeOffset instant) => new(instant, false);
}
