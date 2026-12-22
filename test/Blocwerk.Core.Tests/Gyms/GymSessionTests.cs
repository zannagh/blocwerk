// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Services;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>A session in a gym: it is the person's one live session, and it ends, enters the history and is forgotten as a wall session is.</summary>
public sealed class GymSessionTests
{
    [Fact]
    public async Task ASession_IsOnAWallOrInAGym_NeverBothAndNeverNeither()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var (gymId, _) = await GymKit.GymAsync(w.Harness);

        foreach (var (wallId, gym) in new (Guid?, Guid?)[] { (w.Harness.WallId, gymId), (null, null) })
        {
            await using var db = w.Harness.CreateContext();
            db.ClimbingSessions.Add(new ClimbingSession { UserId = w.Harness.Owner.Id, WallId = wallId, GymId = gym });
            await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
        }

        var onWall = await w.StartAsync();
        var inGym = await w.Sessions.StartGymSessionAsync(gymId);
        var live = await w.Sessions.GetActiveSessionAsync();

        Assert.NotNull((await w.SessionAsync(onWall.Id)).EndedAt);
        Assert.Equal((inGym.Id, (Guid?)null, (Guid?)gymId, "Blockhaus"), (live!.Id, live.WallId, live.GymId, live.GymName));
        var back = await w.StartAsync();
        Assert.NotNull((await w.SessionAsync(inGym.Id)).EndedAt);
        Assert.Equal(((Guid?)w.Harness.WallId, (Guid?)null), (back.WallId, back.GymId));
    }

    [Fact]
    public async Task AReplayedStart_AnswersTheSameSession_AndAKeyOfAnotherGymIsRefused()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var ((gymId, _), (otherGym, _)) = (await GymKit.GymAsync(w.Harness, "A"), await GymKit.GymAsync(w.Harness, "B"));
        var key = Guid.NewGuid();

        var first = await w.Sessions.StartGymSessionAsync(gymId, key);
        var again = await w.Sessions.StartGymSessionAsync(gymId, key);

        Assert.Equal(first.Id, again.Id);
        Assert.Null((await w.SessionAsync(first.Id)).EndedAt);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => w.Sessions.StartGymSessionAsync(otherGym, key));
        await Assert.ThrowsAsync<InvalidOperationException>(() => w.Sessions.StartGymSessionAsync(Guid.NewGuid()));
    }

    [Fact]
    public async Task AnEndedGymSession_GivesItsTimesToTheActivityOfTheClimbsLoggedInIt()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var (gymId, _) = await GymKit.GymAsync(w.Harness);
        var session = await w.Sessions.StartGymSessionAsync(gymId);
        var climb = await GymKit.AscentsAs(w.Harness, w.Harness.Owner).LogAsync(gymId, "6B", AttemptType.Send, w.After(TimeSpan.FromMinutes(30)));
        var end = w.After(TimeSpan.FromMinutes(30));

        var finished = await w.Sessions.FinishSessionAsync(session.Id, gymId);

        Assert.Equal((climb.ActivityId, false, (DateTimeOffset?)end), (finished!.ActivityId, finished.AutoClosed, finished.EndedAt));
        var activity = Assert.Single(await w.ActivitiesAsync());
        Assert.Equal((ActivityTimeSource.LiveSession, (DateTimeOffset?)SessionHistoryWorld.Evening, (DateTimeOffset?)end, 60),
            (activity.TimeSource, activity.TimedStart, activity.TimedEnd, ActivityDuration.Minutes(activity)));
        Assert.Null(await w.Sessions.FinishSessionAsync(session.Id, Guid.NewGuid()));
    }

    [Fact]
    public async Task AGymSession_StaysLiveWhileClimbsAreLoggedInItsGym_AndIsForgottenOnceTheyStop()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var ((gymId, _), (otherGym, _)) = (await GymKit.GymAsync(w.Harness, "A"), await GymKit.GymAsync(w.Harness, "B"));
        var ascents = GymKit.AscentsAs(w.Harness, w.Harness.Owner);
        var session = await w.Sessions.StartGymSessionAsync(gymId);
        var last = w.After(TimeSpan.FromHours(3));
        await ascents.LogAsync(gymId, "6B", AttemptType.Send, last);

        w.After(TimeSpan.FromHours(3));
        var live = await w.Sessions.GetActiveSessionAsync();
        await ascents.LogAsync(otherGym, "6B", AttemptType.Send, w.Clock.GetUtcNow());
        w.After(TimeSpan.FromHours(2));
        var gone = await w.Sessions.GetActiveSessionAsync();

        Assert.Equal((session.Id, (DateTimeOffset?)last.Add(ActivityGrouping.Gap)), (live!.Id, live.ClosesAt));
        Assert.Null(gone);
        var closed = await w.SessionAsync(session.Id);
        Assert.Equal((true, (DateTimeOffset?)last, (Guid?)null), (closed.AutoClosed, closed.EndedAt, closed.ActivityId));
    }

    [Fact]
    public async Task TheDeviceRoutes_LogListAndDeleteMyClimbs_AndStartAndFinishMySession()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var ((gymId, _), (otherGym, _)) = (await GymKit.GymAsync(w.Harness), await GymKit.GymAsync(w.Harness, "Other"));
        var api = new DeviceGymAscentsController(GymKit.AscentsAs(w.Harness, w.Harness.Owner));
        var inGym = new DeviceGymSessionsController(w.Sessions, w.Progression);
        var body = new DeviceGymAscentRequest { Grade = "6B", Type = "send", LoggedAt = SessionHistoryWorld.Evening, ClientRequestId = Guid.NewGuid() };

        var logged = Ok<DeviceGymAscent>(await api.Log(gymId, body, default));
        Assert.Equal(logged, Ok<DeviceGymAscent>(await api.Log(gymId, body, default)));
        Assert.Equal(("6B", "Send", (Guid?)gymId), (logged.Grade, logged.Type, logged.GymId));
        Assert.Contains(logged.Id.ToString(), System.Text.Json.JsonSerializer.Serialize(Assert.IsType<OkObjectResult>(await api.List(gymId, ct: default)).Value));
        var session = Ok<SessionResponse>(await inGym.StartSession(gymId, null));
        Assert.Equal(((Guid?)null, (Guid?)gymId, "Blockhaus"), (session.WallId, session.GymId, session.GymName));
        w.After(TimeSpan.FromMinutes(20));
        var finished = Ok<SessionFinishResponse>(await inGym.FinishSession(gymId, session.Id));
        Assert.Equal((false, logged.ActivityId), (finished.AutoClosed, finished.Activity?.Id));

        Refused(await api.Log(gymId, new DeviceGymAscentRequest { Grade = "6B", Type = "2" }, default), 400);
        Refused(await api.Log(gymId, null, default), 400);
        Refused(await api.Log(gymId, new DeviceGymAscentRequest { Grade = "hard", Type = "Send" }, default), 400, GymAscentService.GradeMessage);
        Refused(await api.Log(gymId, new DeviceGymAscentRequest { Grade = "6B", Type = "Send", ClientRequestId = Guid.Empty }, default), 400, ClientRequestIds.EmptyMessage);
        Refused(await api.Log(otherGym, body, default), 400, GymAscentService.ReusedRequestIdMessage);
        Refused(await api.Log(Guid.NewGuid(), new DeviceGymAscentRequest { Grade = "6B", Type = "Send" }, default), 404, GymService.NotFoundMessage);
        Refused(await inGym.StartSession(Guid.NewGuid(), null), 404, GymService.NotFoundMessage);
        Refused(await inGym.FinishSession(gymId, (await w.StartAsync()).Id), 404);
        Refused(await api.Delete(gymId, Guid.NewGuid(), default), 404);
        Assert.IsType<NoContentResult>(await api.Delete(gymId, logged.Id, default));
    }

    private static T Ok<T>(IActionResult result) => Assert.IsAssignableFrom<T>(Assert.IsType<OkObjectResult>(result).Value);

    private static void Refused(IActionResult result, int status, string? message = null)
    {
        var refused = Assert.IsType<ObjectResult>(result);
        Assert.Equal(status, refused.StatusCode);
        var error = Assert.IsType<ApiErrorResponse>(refused.Value);
        Assert.True(message is null || message == error.Message, error.Message);
    }
}
