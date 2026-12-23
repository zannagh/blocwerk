// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests;

/// <summary>A wall with one boulder, a clock at an evening in the past, and the services that read it.</summary>
internal sealed class SessionHistoryWorld : IDisposable
{
    public static readonly DateTimeOffset Evening = new(2026, 3, 10, 18, 0, 0, TimeSpan.Zero);

    public Guid BoulderId { get; private set; }

    private SessionHistoryWorld(WallTestHarness harness)
    {
        Harness = harness;
    }

    public WallTestHarness Harness { get; }

    public MutableTestClock Clock { get; } = new(Evening);

    public ISessionService Sessions => SessionsFrom(null);

    public ISessionService SessionsFrom(SessionSide? side) => new SessionService(
        Harness.DbContextFactory, Harness.CurrentUser, NullLogger<SessionService>.Instance, clock: Clock, side: new TestCallerSide(side));

    public ProgressionService Progression => new(
        Harness.DbContextFactory, MeProfileControllerTests.RealCurrentUser(Harness, Harness.ActingUser), Harness.WallService, NullLogger<ProgressionService>.Instance);

    public static async Task<SessionHistoryWorld> CreateAsync(PostgresTestDatabase? postgres = null)
    {
        var world = new SessionHistoryWorld(postgres is null ? new WallTestHarness() : new WallTestHarness(postgres));
        await world.Harness.SeedWallAsync(holdCount: 0);
        await using var db = world.Harness.CreateContext();
        var boulder = new Boulder { WallId = world.Harness.WallId, Name = "Traverse", CreatedByUserId = world.Harness.Owner.Id };
        db.Boulders.Add(boulder);
        await db.SaveChangesAsync();
        world.BoulderId = boulder.Id;
        return world;
    }

    /// <summary>The clock's time, moved on first.</summary>
    public DateTimeOffset After(TimeSpan time)
    {
        Clock.Advance(time);
        return Clock.GetUtcNow();
    }

    public Task<ClimbingSession> StartAsync() => Sessions.StartSessionAsync(Harness.WallId);

    /// <summary>Logs a tick as the app does: attached to the activity grouping picks for its time.</summary>
    public async Task<Guid> LogAsync(DateTimeOffset at)
    {
        await using var db = Harness.CreateContext();
        var activityId = await Helpers.ActivityGrouping.ResolveActivityIdAsync(db, Harness.Owner.Id, at, Harness.WallId);
        db.Attempts.Add(new Attempt
        {
            UserId = Harness.Owner.Id,
            BoulderId = BoulderId,
            Type = AttemptType.Send,
            Timestamp = at,
            ActivityId = activityId,
        });
        await db.SaveChangesAsync();
        return activityId;
    }

    public async Task<ClimbingSession> SessionAsync(Guid id)
    {
        await using var db = Harness.CreateContext();
        return await db.ClimbingSessions.IgnoreQueryFilters().AsNoTracking().SingleAsync(s => s.Id == id);
    }

    public async Task<List<Activity>> ActivitiesAsync()
    {
        await using var db = Harness.CreateContext();
        return (await db.Activities.AsNoTracking().ToListAsync()).OrderBy(a => a.StartedAt).ToList();
    }

    public async Task<ActivityDetail> DetailAsync(Guid activityId) => (await Progression.GetActivityAsync(activityId))!;

    public MeSessionFinishController Controller(User user)
    {
        Harness.ActingUser = user;
        return new MeSessionFinishController(Sessions, Progression)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = DeviceKeyTestPrincipals.Device() } },
        };
    }

    public MeSessionEditController EditController(User user)
    {
        Harness.ActingUser = user;
        return new MeSessionEditController(Sessions)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { User = DeviceKeyTestPrincipals.Device() } },
        };
    }

    public void Dispose() => Harness.Dispose();
}
