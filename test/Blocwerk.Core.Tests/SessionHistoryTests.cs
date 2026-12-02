// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests;

/// <summary>A session the climber ends enters the history, and gives an activity its length.</summary>
public sealed class SessionHistoryTests
{
    private static TimeSpan Minutes(int minutes) => TimeSpan.FromMinutes(minutes);

    [Theory]
    [InlineData(9, 0)]
    [InlineData(10, 1)]
    public async Task ASessionWithoutClimbs_EntersTheHistoryFromTenMinutes(int length, int entries)
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var session = await w.StartAsync();
        w.Clock.Advance(Minutes(length));

        var finished = await w.Sessions.FinishSessionAsync(session.Id);

        var activities = await w.ActivitiesAsync();
        Assert.Equal(entries, activities.Count);
        Assert.Equal(activities.SingleOrDefault()?.Id, finished!.ActivityId);
        if (entries == 1)
        {
            var detail = await w.DetailAsync(activities[0].Id);
            Assert.Equal((10, ActivityTimeSource.LiveSession, false), (detail.DurationMinutes, detail.TimeSource, detail.DurationIsManual));
            Assert.Equal(w.Harness.WallId, activities[0].WallId);
        }
    }

    [Fact]
    public async Task AnOverlappedActivity_TakesTheSessionsLength_AndKeepsItsGroupingTimes()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var session = await w.StartAsync();
        var first = await w.LogAsync(w.After(Minutes(20)));
        await w.LogAsync(w.After(Minutes(30)));
        w.Clock.Advance(Minutes(25));

        await w.Sessions.EndSessionAsync();

        var activity = Assert.Single(await w.ActivitiesAsync());
        Assert.Equal(first, activity.Id);
        Assert.Equal((SessionHistoryWorld.Evening + Minutes(20), SessionHistoryWorld.Evening + Minutes(50)), (activity.StartedAt, activity.LastEventAt));
        Assert.Equal(75, (await w.DetailAsync(first)).DurationMinutes);
        Assert.Equal(first, (await w.SessionAsync(session.Id)).ActivityId);

        // A tick logged afterwards still joins the same activity.
        Assert.Equal(first, await w.LogAsync(w.After(Minutes(60))));
    }

    [Fact]
    public async Task ATypedLength_Wins()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var session = await w.StartAsync();
        var activity = await w.LogAsync(w.After(Minutes(5)));
        await w.Progression.UpdateActivityDurationAsync(activity, 42);
        w.Clock.Advance(Minutes(90));

        await w.Sessions.FinishSessionAsync(session.Id);

        var detail = await w.DetailAsync(activity);
        Assert.Equal((42, true), (detail.DurationMinutes, detail.DurationIsManual));
    }

    [Fact]
    public async Task TwoSessionsOfOneActivity_CoverItFromFirstStartToLastEnd()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        await w.StartAsync();
        var activity = await w.LogAsync(w.After(Minutes(10)));
        w.Clock.Advance(Minutes(20));
        await w.Sessions.EndSessionAsync();
        w.Clock.Advance(Minutes(15));
        await w.StartAsync();
        await w.LogAsync(w.After(Minutes(10)));
        w.Clock.Advance(Minutes(5));
        await w.Sessions.EndSessionAsync();

        Assert.Single(await w.ActivitiesAsync());
        Assert.Equal(60, (await w.DetailAsync(activity)).DurationMinutes);
    }

    [Fact]
    public async Task ASessionOverTwoActivities_LeavesBothTheirOwnLength()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        // Across UTC midnight: grouping starts a second activity there, while the session runs on.
        w.Clock.Advance(TimeSpan.FromHours(5));
        var session = await w.StartAsync();
        await w.LogAsync(w.After(Minutes(30)));
        var later = await w.LogAsync(w.After(Minutes(60)));
        w.Clock.Advance(Minutes(10));

        var finished = await w.Sessions.FinishSessionAsync(session.Id);

        Assert.Equal(later, finished!.ActivityId);
        Assert.Equal(2, (await w.ActivitiesAsync()).Count);
        Assert.All(await w.ActivitiesAsync(), a => Assert.Equal(ActivityTimeSource.Events, a.TimeSource));
    }

    [Fact]
    public async Task Finish_IsSafeToRepeat_AndAnswersTheActivity()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var session = await w.StartAsync();
        w.Clock.Advance(Minutes(30));
        var controller = w.Controller(w.Harness.Owner);

        var first = Body(await controller.Finish(session.Id));
        w.Clock.Advance(Minutes(30));
        var again = Body(await controller.Finish(session.Id));

        Assert.Equal(first.Session.EndedAt, again.Session.EndedAt);
        Assert.Equal(first.Activity!.Id, again.Activity!.Id);
        Assert.Equal(30, again.Activity.DurationMinutes);
        Assert.False(again.AutoClosed);
        Assert.Single(await w.ActivitiesAsync());
    }

    [Fact]
    public async Task SomeoneElsesSession_IsA404_AndStaysOpen()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var session = await w.StartAsync();
        var other = await w.Harness.AddMemberAsync("other@test", WallRole.Member);

        Assert.IsType<NotFoundObjectResult>(await w.Controller(other).Finish(session.Id));

        Assert.Null((await w.SessionAsync(session.Id)).EndedAt);
    }

    [Fact]
    public async Task ASaveFromAStaleRead_IsRefused_SoASessionEntersTheHistoryOnce()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var session = await w.StartAsync();
        await using var stale = w.Harness.CreateContext();
        var read = await stale.ClimbingSessions.IgnoreQueryFilters().SingleAsync(s => s.Id == session.Id);
        w.Clock.Advance(Minutes(30));
        await w.Sessions.FinishSessionAsync(session.Id);

        read.EndedAt = w.Clock.GetUtcNow();

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => stale.SaveChangesAsync());
    }

    private static SessionFinishResponse Body(IActionResult result) =>
        Assert.IsType<SessionFinishResponse>(Assert.IsType<OkObjectResult>(result).Value);
}
