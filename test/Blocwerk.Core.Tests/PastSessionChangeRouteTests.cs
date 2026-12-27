// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Services.Sessions;
using Blocwerk.Core.Tests.Gyms;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Mvc;
using static Blocwerk.Core.Tests.LogMoveKit;
using static Blocwerk.Core.Tests.PastChangeKit;

namespace Blocwerk.Core.Tests;

/// <summary><c>PUT /api/v1/me/sessions/{id}/time</c>: its answer, its refusals, and a change that keeps losing to another.</summary>
public sealed class PastSessionChangeRouteTests
{
    [Fact]
    public async Task TheAnswer_CarriesWhereItWasForUndo()
    {
        using var h = new WallTestHarness();
        var (session, _) = await PastAsync(h, await BoulderAsync(h), 10, 50, 70);

        var answer = await ChangeAsync(h, session.Id, new() { StartedAt = To.ToString("O"), Minutes = 30 }, Changes(h, h.Owner));

        var body = Assert.IsType<PastSessionTimeResponse>(Assert.IsType<OkObjectResult>(answer).Value);
        Assert.Equal((Day, 120), (body.From.StartedAt, body.From.Minutes));
        Assert.Equal((2, false), (body.Held, body.CanUndo));
        Assert.Equal((session.Id, To), (body.Session.Id, body.Session.StartedAt));
    }

    [Theory]
    [InlineData("2026-12-14T18:00:00", 60, 400)]
    [InlineData(null, 60, 400)]
    [InlineData("2026-12-14T18:00:00Z", null, 400)]
    public async Task ABodyWithoutAnOffsetOrALength_Answers400(string? startedAt, int? minutes, int status)
    {
        using var h = new WallTestHarness();
        var (session, _) = await PastAsync(h, await BoulderAsync(h), 10);

        var answer = await ChangeAsync(h, session.Id, new() { StartedAt = startedAt, Minutes = minutes }, Changes(h, h.Owner));

        Assert.Equal(status, Assert.IsType<ObjectResult>(answer).StatusCode);
    }

    [Fact]
    public async Task ARefusalOfTheService_Answers400_AndAnotherClimbersSession404()
    {
        using var h = new WallTestHarness();
        var (session, _) = await PastAsync(h, await BoulderAsync(h), 10);
        var body = new PastSessionTimeRequest { StartedAt = To.ToString("O"), Minutes = 5 };
        var other = await GymKit.AccountAsync(h, "other");

        Assert.Equal(400, Assert.IsType<ObjectResult>(await ChangeAsync(h, session.Id, body, Changes(h, h.Owner))).StatusCode);
        body.Minutes = 60;
        Assert.Equal(404, Assert.IsType<ObjectResult>(await ChangeAsync(h, session.Id, body, Changes(h, other))).StatusCode);
    }

    [Fact]
    public async Task TwoLostSaves_AreTriedAgain_AndTheThirdChanges()
    {
        using var h = new WallTestHarness();
        var (session, _) = await PastAsync(h, await BoulderAsync(h), 10);
        var contexts = new InterceptedDbContextFactory(h.DbContextFactory.ConnectionString, [new ConflictingSaves(2)]);

        var changed = await Changes(h, h.Owner, contexts).ChangeAsync(session.Id, To, 60);

        Assert.Equal(To, changed!.Session.StartedAt);
        Assert.Equal(To, (await StoredAsync(h, session.Id)).StartedAt);
    }

    [Fact]
    public async Task ThreeLostSaves_Answer409_AndNothingIsWritten()
    {
        using var h = new WallTestHarness();
        var (session, _) = await PastAsync(h, await BoulderAsync(h), 10);
        var contexts = new InterceptedDbContextFactory(h.DbContextFactory.ConnectionString, [new ConflictingSaves(3)]);

        var answer = await ChangeAsync(h, session.Id, new() { StartedAt = To.ToString("O"), Minutes = 60 }, Changes(h, h.Owner, contexts));

        var refused = Assert.IsType<ObjectResult>(answer);
        Assert.Equal(409, refused.StatusCode);
        Assert.Contains(PastSessionConflictException.Text, JsonSerializer.Serialize(refused.Value), StringComparison.Ordinal);
        Assert.Equal(Day, (await StoredAsync(h, session.Id)).StartedAt);
        Assert.Equal([Day.AddMinutes(10)], await TickTimesAsync(h, session.ActivityId!.Value));
    }

    private static Task<IActionResult> ChangeAsync(WallTestHarness h, Guid sessionId, PastSessionTimeRequest body, IPastSessionChangeService changes) =>
        new MePastLoggingController(GymKit.SessionsAs(h, h.Owner)).ChangeTime(sessionId, body, changes, default);
}
