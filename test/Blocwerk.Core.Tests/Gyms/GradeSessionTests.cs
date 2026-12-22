// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>
/// A live session in no place (no wall, no gym): it is the person's one live session, the routes older app builds call
/// never answer it, and it ends, enters the history and is forgotten as any session is.
/// </summary>
public sealed class GradeSessionTests
{
    [Fact]
    public async Task ASessionInNoPlace_IsTheOneLiveSession_EndingAndEndedByTheOthers()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var (gymId, _) = await GymKit.GymAsync(w.Harness);

        var onWall = await w.StartAsync();
        var byGrade = await w.Sessions.StartGradeSessionAsync();
        var live = await w.Sessions.GetActiveSessionAsync();
        var inGym = await w.Sessions.StartGymSessionAsync(gymId);

        Assert.NotNull((await w.SessionAsync(onWall.Id)).EndedAt);
        Assert.Equal((byGrade.Id, (Guid?)null, (Guid?)null, (string?)null), (live!.Id, live.WallId, live.GymId, live.GymName));
        Assert.Equal((DateTimeOffset?)SessionHistoryWorld.Evening.Add(ActivityGrouping.Gap), live.ClosesAt);
        Assert.NotNull((await w.SessionAsync(byGrade.Id)).EndedAt);
        Assert.Null((await w.SessionAsync(inGym.Id)).EndedAt);
    }

    [Fact]
    public async Task TheRoutesOlderBuildsCall_NeverAnswerASessionWithoutAWall_TheNewRouteAnswersAny()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var (gymId, _) = await GymKit.GymAsync(w.Harness);
        var old = new MeSessionsController(w.Sessions);
        var gyms = new DeviceGymAscentsController(GymKit.AscentsAs(w.Harness, w.Harness.Owner), w.Sessions, w.Progression);
        var any = new MeGradeSessionsController(w.Sessions, w.Progression);

        Assert.Equal(404, Assert.IsType<ObjectResult>(await any.Active()).StatusCode);
        var byGrade = Ok<PlacedSessionResponse>(await any.StartByGrade(null));
        Assert.IsType<NotFoundObjectResult>(await old.GetActive());
        Assert.Equal(404, Assert.IsType<ObjectResult>(await gyms.ActiveSession()).StatusCode);
        var read = Ok<PlacedSessionResponse>(await any.Active());
        Assert.Equal((byGrade.Id, "none", (Guid?)null, (Guid?)null), (read.Id, read.Place, read.WallId, read.GymId));

        // A start on a wall with the key of a session in no place answers a refusal, never that session.
        var key = Guid.NewGuid();
        var keyed = Ok<PlacedSessionResponse>(await any.StartByGrade(new DeviceGymSessionRequest { ClientRequestId = key }));
        Assert.IsType<BadRequestObjectResult>(await old.Start(new StartSessionRequest { WallId = w.Harness.WallId, ClientRequestId = key }));
        Assert.Equal(keyed.Id, Ok<PlacedSessionResponse>(await any.Active()).Id);

        await w.Sessions.StartGymSessionAsync(gymId);
        Assert.IsType<NotFoundObjectResult>(await old.GetActive());
        Assert.Equal("gym", Ok<PlacedSessionResponse>(await any.Active()).Place);

        var onWall = await w.StartAsync();
        var known = Assert.IsType<SessionResponse>(Assert.IsType<OkObjectResult>(await old.GetActive()).Value);
        Assert.Equal((onWall.Id, (Guid?)w.Harness.WallId), (known.Id, known.WallId));
        Assert.Equal("wall", Ok<PlacedSessionResponse>(await any.Active()).Place);
    }

    [Fact]
    public async Task AReplayedStart_AnswersTheSameSession_AndAKeyBelongsToOnePlace()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var (gymId, _) = await GymKit.GymAsync(w.Harness);
        var (key, wallKey) = (Guid.NewGuid(), Guid.NewGuid());

        var first = await w.Sessions.StartGradeSessionAsync(key);
        var again = await w.Sessions.StartGradeSessionAsync(key);

        Assert.Equal(first.Id, again.Id);
        Assert.Null((await w.SessionAsync(first.Id)).EndedAt);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => w.Sessions.StartSessionAsync(w.Harness.WallId, key));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => w.Sessions.StartGymSessionAsync(gymId, key));
        await w.Sessions.StartSessionAsync(w.Harness.WallId, wallKey);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => w.Sessions.StartGradeSessionAsync(wallKey));
    }

    [Fact]
    public async Task ASessionInNoPlace_StaysLiveByClimbsWithoutAGym_NotByThoseOfAGymOrOfADeletedOne()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var (gymId, _) = await GymKit.GymAsync(w.Harness);
        var ascents = GymKit.AscentsAs(w.Harness, w.Harness.Owner);
        var session = await w.Sessions.StartGradeSessionAsync();
        var last = w.After(TimeSpan.FromHours(3));
        await ascents.LogAsync(null, "6B", AttemptType.Send, last);

        w.After(TimeSpan.FromHours(3));
        var live = await w.Sessions.GetActiveSessionAsync();
        await ascents.LogAsync(gymId, "6B", AttemptType.Send, w.Clock.GetUtcNow());
        await GymKit.DeleteAsync(w.Harness, gymId);
        w.After(TimeSpan.FromHours(2));
        var gone = await w.Sessions.GetActiveSessionAsync();

        Assert.Equal((session.Id, (DateTimeOffset?)last.Add(ActivityGrouping.Gap)), (live!.Id, live.ClosesAt));
        Assert.Null(gone);
        var closed = await w.SessionAsync(session.Id);
        Assert.Equal((true, (DateTimeOffset?)last, (Guid?)null), (closed.AutoClosed, closed.EndedAt, closed.ActivityId));
    }

    [Fact]
    public async Task ASessionInNoPlace_IsKeptAndFinishedOnTheSessionRoutes_AndGivesItsTimesToItsActivity()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var owner = w.Harness.Owner;
        var session = await w.Sessions.StartGradeSessionAsync();
        var climb = await GymKit.AscentsAs(w.Harness, owner).LogAsync(null, "6B", AttemptType.Send, w.After(TimeSpan.FromMinutes(30)));
        var end = w.After(TimeSpan.FromMinutes(30));

        var kept = Ok<SessionResponse>(await w.EditController(owner).Keep(session.Id));
        var finished = Ok<SessionFinishResponse>(await w.Controller(owner).Finish(session.Id));

        Assert.Equal((session.Id, (Guid?)null, (Guid?)null), (kept.Id, kept.WallId, kept.GymId));
        Assert.Equal((false, climb.ActivityId, (DateTimeOffset?)end), (finished.AutoClosed, finished.Activity?.Id, finished.Session.EndedAt));
        var activity = Assert.Single(await w.ActivitiesAsync());
        Assert.Equal((ActivityTimeSource.LiveSession, (DateTimeOffset?)SessionHistoryWorld.Evening, (DateTimeOffset?)end, 60),
            (activity.TimeSource, activity.TimedStart, activity.TimedEnd, ActivityDuration.Minutes(activity)));
    }

    [Fact]
    public async Task ASuspendedDeletedOrSignedOutCaller_StartsNoSession_AndAddsNone()
    {
        using var h = new WallTestHarness();
        var (suspended, deleted) = (await GymKit.AccountAsync(h, "suspended", suspended: true), await GymKit.AccountAsync(h, "deleted"));
        deleted.DeletedAt = DateTimeOffset.UtcNow;

        foreach (var who in new User?[] { suspended, deleted, null })
        {
            await Assert.ThrowsAsync<UnauthorizedAccessException>(() => GymKit.SessionsAs(h, who).StartGradeSessionAsync());
            await Assert.ThrowsAsync<UnauthorizedAccessException>(
                () => GymKit.SessionsAs(h, who).AddPastSessionAsync(null, DateTimeOffset.UtcNow.AddHours(-3), 60));
        }

        await using var db = h.CreateContext();
        Assert.Empty(await db.ClimbingSessions.ToListAsync());
    }

    private static T Ok<T>(IActionResult result) => Assert.IsAssignableFrom<T>(Assert.IsType<OkObjectResult>(result).Value);
}
