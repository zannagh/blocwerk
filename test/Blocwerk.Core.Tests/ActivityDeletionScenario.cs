// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services.Activities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests;

/// <summary>A wall with one boulder, and activities holding one row of every kind that can be logged in one.</summary>
internal static class ActivityDeletionScenario
{
    public static async Task<Guid> BoulderAsync(WallTestHarness h)
    {
        await h.SeedWallAsync(holdCount: 0);
        await using var db = h.CreateContext();
        var boulder = new Boulder { WallId = h.WallId, Name = "Traverse", CreatedByUserId = h.Owner.Id };
        db.Boulders.Add(boulder);
        await db.SaveChangesAsync();
        return boulder.Id;
    }

    public static async Task<Guid> FullActivityAsync(WallTestHarness h, Guid userId, Guid boulderId)
    {
        await using var db = h.CreateContext();
        var at = DateTimeOffset.UtcNow.AddHours(-2);
        var activity = new Activity
        {
            UserId = userId, WallId = h.WallId, StartedAt = at, LastEventAt = at,
            HealthStart = at, HealthEnd = at.AddHours(1), Effort = 6, SessionRating = 4,
        };
        var attempt = new Attempt { UserId = userId, BoulderId = boulderId, Type = AttemptType.Send, ActivityId = activity.Id, Timestamp = at };
        db.AddRange(
            activity,
            attempt,
            new ActivityLogEntry
            {
                WallId = h.WallId, BoulderId = boulderId, AttemptId = attempt.Id, UserId = userId,
                Type = ActivityType.AttemptLogged, Details = "Send",
            },
            new HangboardSession { UserId = userId, ActivityId = activity.Id, EdgeSizeMm = 20, Sets = 3, Timestamp = at },
            new PullupSession { UserId = userId, ActivityId = activity.Id, Repetitions = 5, Sets = 3, Timestamp = at },
            new ClimbingSession { UserId = userId, WallId = h.WallId, ActivityId = activity.Id, StartedAt = at, EndedAt = at.AddHours(1) },
            new ExternalAscent
            {
                UserId = userId, ActivityId = activity.Id, ExternalId = $"tick-{activity.Id:N}", ClimbName = "Gym blue",
                LoggedAt = at, Type = AttemptType.Send,
            });
        await db.SaveChangesAsync();
        return activity.Id;
    }

    /// <summary>How many rows of every kind the user has: activity, attempt, wall entry, hangboard, pull-ups, session, ascent.</summary>
    public static async Task<int[]> RowsOfAsync(WallTestHarness h, Guid userId)
    {
        await using var db = h.CreateContext();
        return
        [
            await db.Activities.CountAsync(x => x.UserId == userId),
            await db.Attempts.CountAsync(x => x.UserId == userId),
            await db.ActivityLog.CountAsync(x => x.UserId == userId && x.Type == ActivityType.AttemptLogged),
            await db.HangboardSessions.CountAsync(x => x.UserId == userId),
            await db.PullupSessions.CountAsync(x => x.UserId == userId),
            await db.ClimbingSessions.CountAsync(x => x.UserId == userId),
            await db.ExternalAscents.CountAsync(x => x.UserId == userId),
        ];
    }

    public static ActivityDeletionService Service(WallTestHarness h, User user) =>
        new(h.DbContextFactory, MeProfileControllerTests.RealCurrentUser(h, user), NullLogger<ActivityDeletionService>.Instance);
}
