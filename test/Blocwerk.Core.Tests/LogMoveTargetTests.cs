// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Services.Activities;
using Microsoft.EntityFrameworkCore;
using static Blocwerk.Core.Tests.LogMoveKit;

namespace Blocwerk.Core.Tests;

/// <summary>Where a moved climb lands when more than one entry or session could take it.</summary>
public sealed class LogMoveTargetTests
{
    [Fact]
    public async Task TwoEntriesWhoseSpansBothHoldTheTime_TheOneThatStartedLaterTakesIt()
    {
        using var h = new WallTestHarness();
        var boulder = await BoulderAsync(h);
        var day = Day.AddDays(-3);
        var earlier = await EntryAsync(h, day.AddHours(-3), day.AddHours(1));
        var later = await EntryAsync(h, day.AddHours(-1), day.AddHours(2));
        var tick = await TickAsync(h, boulder, Day);

        var moved = await Service(h, h.Owner).MoveAttemptAsync(tick.Id, At(day));

        Assert.Equal((later, (Guid?)null), (moved!.ActivityId, moved.SessionId));
        var kept = await ActivityAsync(h, earlier);
        Assert.Equal((day.AddHours(-3), day.AddHours(1)), (kept!.StartedAt, kept.LastEventAt));
        var took = await ActivityAsync(h, later);
        Assert.Equal((day.AddHours(-1), day.AddHours(2)), (took!.StartedAt, took.LastEventAt));
    }

    [Fact]
    public async Task IntoAPastSessionStillOpenForLogging_ItJoinsThatSession_WhichStaysOpen()
    {
        using var h = new WallTestHarness();
        var boulder = await BoulderAsync(h);
        var past = await SessionAsync(h, Day.AddDays(-3).AddHours(-1), TimeSpan.FromHours(2), addedAfterwards: true);
        var opened = DateTimeOffset.UtcNow.AddMinutes(-20);
        await ChangeSessionAsync(h, past.Id, s => s.LoggingOpenedAt = opened);
        var tick = await TickAsync(h, boulder, Day);

        var moved = await Service(h, h.Owner).MoveAttemptAsync(tick.Id, At(Day.AddDays(-3).AddMinutes(15)));

        Assert.Equal((past.Id, past.ActivityId!.Value), (moved!.SessionId, moved.ActivityId));
        var stored = await SessionOfAsync(h, past.Id);
        Assert.Equal((past.StartedAt, past.EndedAt, (DateTimeOffset?)opened), (stored.StartedAt, stored.EndedAt, stored.LoggingOpenedAt));
    }

    [Fact]
    public async Task IntoTheTimeOfARunningLiveSession_ItLandsInItsEntry_AndTheSessionRunsOn()
    {
        using var h = new WallTestHarness();
        var (live, moved, to) = await MovedIntoARunningSessionAsync(h, Day.AddDays(-3));

        // Only an ended session takes a moved climb as its own; the running one's entry takes it as any tap.
        Assert.Equal((live.ActivityId!.Value, (Guid?)null), (moved.ActivityId, moved.SessionId));
        Assert.Equal(to, (await ActivityAsync(h, live.ActivityId.Value))!.LastEventAt);
        Assert.Null((await SessionOfAsync(h, live.Id)).EndedAt);
    }

    [Fact]
    public async Task IntoARunningLiveSession_PastTheClimbersMidnight_ItGetsTheNewDaysEntry_AsATapDoes()
    {
        using var h = new WallTestHarness();
        var lateEvening = new DateTimeOffset(Day.UtcDateTime.Date.AddDays(-3).AddHours(23.75), TimeSpan.Zero);
        var (live, moved, to) = await MovedIntoARunningSessionAsync(h, lateEvening);

        Assert.NotEqual(live.ActivityId!.Value, moved.ActivityId);
        Assert.Null(moved.SessionId);
        Assert.Equal(to, (await ActivityAsync(h, moved.ActivityId))!.StartedAt);
        Assert.Equal(lateEvening, (await ActivityAsync(h, live.ActivityId.Value))!.LastEventAt);
    }

    // A session that started then and still runs; a climb from another day is moved to half an hour after its start.
    private static async Task<(ClimbingSession Live, LogMoved Moved, DateTimeOffset To)> MovedIntoARunningSessionAsync(
        WallTestHarness h, DateTimeOffset started)
    {
        var boulder = await BoulderAsync(h);
        var live = await SessionAsync(h, started, TimeSpan.Zero, addedAfterwards: false);
        await ChangeSessionAsync(h, live.Id, s => s.EndedAt = null);
        var tick = await TickAsync(h, boulder, Day);
        var to = started.AddMinutes(30);

        var moved = await Service(h, h.Owner).MoveAttemptAsync(tick.Id, At(to));

        return (live, moved!, to);
    }

    private static async Task<Guid> EntryAsync(WallTestHarness h, DateTimeOffset start, DateTimeOffset last)
    {
        await using var db = h.CreateContext();
        var activity = new Activity { UserId = h.Owner.Id, WallId = h.WallId, StartedAt = start, LastEventAt = last };
        db.Activities.Add(activity);
        await db.SaveChangesAsync();
        return activity.Id;
    }

    private static async Task ChangeSessionAsync(WallTestHarness h, Guid id, Action<ClimbingSession> change)
    {
        await using var db = h.CreateContext();
        change(await db.ClimbingSessions.SingleAsync(s => s.Id == id));
        await db.SaveChangesAsync();
    }

    private static async Task<ClimbingSession> SessionOfAsync(WallTestHarness h, Guid id)
    {
        await using var db = h.CreateContext();
        return await db.ClimbingSessions.AsNoTracking().SingleAsync(s => s.Id == id);
    }
}
