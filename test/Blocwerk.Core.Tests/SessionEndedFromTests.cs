// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Claims;
using Blocwerk.Authentication.Services;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Mvc;

namespace Blocwerk.Core.Tests;

/// <summary>Which side ended a session, and what a phone is told of it.</summary>
public sealed class SessionEndedFromTests
{
    private static readonly TimeSpan HalfHour = TimeSpan.FromMinutes(30);

    [Theory]
    [InlineData(SessionSide.App)]
    [InlineData(SessionSide.Web)]
    [InlineData(null)]
    public async Task EndAndFinish_NoteTheirSide(SessionSide? side)
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var first = await w.StartAsync();
        w.After(HalfHour);
        await w.SessionsFrom(side).EndSessionAsync();
        var second = await w.StartAsync();
        w.After(HalfHour);
        await w.SessionsFrom(side).FinishSessionAsync(second.Id);

        Assert.Equal((side, side), ((await w.SessionAsync(first.Id)).EndedFrom, (await w.SessionAsync(second.Id)).EndedFrom));
    }

    [Fact]
    public async Task FinishingAgainFromElsewhere_ChangesNothing()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var session = await w.StartAsync();
        w.After(HalfHour);
        await w.SessionsFrom(SessionSide.Web).FinishSessionAsync(session.Id);
        await w.SessionsFrom(SessionSide.App).FinishSessionAsync(session.Id);

        Assert.Equal(SessionSide.Web, (await w.SessionAsync(session.Id)).EndedFrom);
    }

    [Fact]
    public async Task StartingTheNext_EndsTheOpenOneOnTheSideThatStarts()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var first = await w.SessionsFrom(SessionSide.Web).StartSessionAsync(w.Harness.WallId);
        w.After(HalfHour);
        var second = await w.SessionsFrom(SessionSide.App).StartSessionAsync(w.Harness.WallId);

        Assert.Equal(SessionSide.App, (await w.SessionAsync(first.Id)).EndedFrom);
        Assert.Null((await w.SessionAsync(second.Id)).EndedFrom);
    }

    [Fact]
    public async Task AForgottenSession_WasEndedByNobody()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var session = await w.StartAsync();
        w.After(TimeSpan.FromHours(6));
        await w.SessionsFrom(SessionSide.Web).EndSessionAsync();

        var closed = await w.SessionAsync(session.Id);
        Assert.Equal((true, (SessionSide?)null), (closed.AutoClosed, closed.EndedFrom));
    }

    [Fact]
    public async Task ThePhoneIsTold_WhereEverySessionOfAnActivityEnded_AndHowManyTriesWereLogged()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        await w.StartAsync();
        var id = await w.LogAsync(w.After(HalfHour));
        await w.LogAsync(w.After(HalfHour));
        await w.SessionsFrom(SessionSide.Web).EndSessionAsync();
        w.After(HalfHour);
        await w.StartAsync();
        Assert.Equal(id, await w.LogAsync(w.After(HalfHour)));
        await w.SessionsFrom(SessionSide.App).EndSessionAsync();
        await w.SessionsFrom(null).AddPastSessionAsync(null, SessionHistoryWorld.Evening.AddDays(-3), 60);
        await SetLapsAsync(w, id, 4);
        await using var db = w.Harness.CreateContext();
        db.Activities.Add(new Activity { UserId = w.Harness.Owner.Id, StartedAt = SessionHistoryWorld.Evening.AddDays(-5), LastEventAt = SessionHistoryWorld.Evening.AddDays(-5) });
        await db.SaveChangesAsync();

        var page = Assert.IsType<HealthSyncResponse>(
            Assert.IsType<OkObjectResult>(await w.Phone().Sync(SessionHistoryWorld.Evening.AddDays(-30))).Value);

        Assert.Equal([["Web", "App"], ["Unknown"], []], page.Activities.Select(a => a.SessionEnds));
        Assert.Equal([(1, 6), (0, 0), (0, 0)], page.Activities.Select(a => (a.BoulderCount, a.AttemptCount)));
    }

    [Fact]
    public async Task AddedAfterwards_CountsForTheSideItWasAddedOn()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var added = await w.SessionsFrom(SessionSide.Web).AddPastSessionAsync(null, SessionHistoryWorld.Evening.AddDays(-1), 60);

        Assert.Equal(SessionSide.Web, (await w.SessionAsync(added.Id)).EndedFrom);
    }

    [Fact]
    public void APhoneIsTheApp_ABrowserTheWeb_AndAPersonalKeyNeither()
    {
        var browser = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "1")], "Cookies"));

        Assert.Equal(SessionSide.App, CallerSide.Of(DeviceKeyTestPrincipals.Device()));
        Assert.Equal(SessionSide.Web, CallerSide.Of(browser));
        Assert.Null(CallerSide.Of(DeviceKeyTestPrincipals.Plain()));
        Assert.Null(CallerSide.Of(new ClaimsPrincipal(new ClaimsIdentity())));
        Assert.Null(CallerSide.Of(null));
    }

    // Four laps on one of the tries.
    private static async Task SetLapsAsync(SessionHistoryWorld w, Guid activityId, int laps)
    {
        await using var db = w.Harness.CreateContext();
        db.Attempts.First(a => a.ActivityId == activityId).Laps = laps;
        await db.SaveChangesAsync();
    }
}
