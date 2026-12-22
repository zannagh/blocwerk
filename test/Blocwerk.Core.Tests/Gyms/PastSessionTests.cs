// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Services;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>
/// A session added afterwards: stored ended, in the history as one the climber ended, between ten minutes and twelve
/// hours long, never ending in the future, an instant whatever offset it came with, and answered again by its replay key.
/// </summary>
public sealed class PastSessionTests
{
    private static readonly DateTimeOffset Start = SessionHistoryWorld.Evening.AddHours(-3);

    [Fact]
    public async Task APastSession_IsStoredEnded_GivesItsActivityItsTimes_AndLeavesTheLiveSessionOpen()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var (gymId, _) = await GymKit.GymAsync(w.Harness);
        var live = await w.StartAsync();

        var free = await w.Sessions.AddPastSessionAsync(null, Start, 90);
        var inGym = await w.Sessions.AddPastSessionAsync(gymId, Start.AddDays(-1), 60);

        var stored = await w.SessionAsync(free.Id);
        Assert.Equal((Start, (DateTimeOffset?)Start.AddMinutes(90), false, (Guid?)null, (Guid?)null),
            (stored.StartedAt, stored.EndedAt, stored.AutoClosed, stored.WallId, stored.GymId));
        Assert.Equal(((Guid?)gymId, "Blockhaus", (DateTimeOffset?)null), (inGym.GymId, inGym.GymName, inGym.ClosesAt));
        Assert.Null((await w.SessionAsync(live.Id)).EndedAt);
        Assert.Equal(live.Id, (await w.Sessions.GetActiveSessionAsync())!.Id);

        var activities = await w.ActivitiesAsync();
        Assert.Equal([inGym.ActivityId, free.ActivityId], activities.Select(a => (Guid?)a.Id));
        var activity = activities[1];
        Assert.Equal((ActivityTimeSource.LiveSession, (DateTimeOffset?)Start, (DateTimeOffset?)Start.AddMinutes(90), 90),
            (activity.TimeSource, activity.TimedStart, activity.TimedEnd, ActivityDuration.Minutes(activity)));
    }

    [Theory]
    [InlineData(9, false)]
    [InlineData(10, true)]
    [InlineData(720, true)]
    [InlineData(721, false)]
    public async Task APastSession_LastsTenMinutesToTwelveHours(int minutes, bool allowed)
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var start = SessionHistoryWorld.Evening.AddDays(-2);

        if (allowed)
        {
            Assert.Equal((DateTimeOffset?)start.AddMinutes(minutes), (await w.Sessions.AddPastSessionAsync(null, start, minutes)).EndedAt);
            return;
        }

        var refused = await Assert.ThrowsAsync<UserFacingException>(() => w.Sessions.AddPastSessionAsync(null, start, minutes));
        Assert.Equal(SessionService.PastLengthMessage, refused.Message);
        Assert.Empty(await w.ActivitiesAsync());
    }

    [Fact]
    public async Task APastSession_EndsNoLaterThanFiveMinutesFromNow()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var now = SessionHistoryWorld.Evening;

        var refused = await Assert.ThrowsAsync<UserFacingException>(() => w.Sessions.AddPastSessionAsync(null, now.AddMinutes(-54), 60));
        var justOver = await w.Sessions.AddPastSessionAsync(null, now.AddMinutes(-56), 60);

        Assert.Equal(SessionService.PastEndMessage, refused.Message);
        Assert.Equal((DateTimeOffset?)now.AddMinutes(4), justOver.EndedAt);
    }

    [Theory]
    [InlineData("9999-12-31T23:55:00Z", SessionService.PastEndMessage)]
    [InlineData("0202-03-10T15:00:00Z", SessionService.PastStartMessage)]
    [InlineData("1999-12-31T23:59:59Z", SessionService.PastStartMessage)]
    public async Task AStartAtEitherEndOfTheCalendar_IsABadRequest_AndStoresNothing(string start, string message)
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var api = new MeGradeSessionsController(w.Sessions, w.Progression);

        Refused(await api.AddPast(new PastSessionRequest { StartedAt = start, Minutes = 90 }), 400, message);

        Assert.Empty(await w.ActivitiesAsync());
        Assert.Equal(SessionService.EarliestPast, (await w.Sessions.AddPastSessionAsync(null, SessionService.EarliestPast, 90)).StartedAt);
    }

    [Fact]
    public async Task TheKeyOfAPastSession_StartsNoLiveOne_InNoPlaceNorInAGym()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var (gymId, _) = await GymKit.GymAsync(w.Harness);
        var (key, gymKey) = (Guid.NewGuid(), Guid.NewGuid());
        await w.Sessions.AddPastSessionAsync(null, Start, 90, key);
        await w.Sessions.AddPastSessionAsync(gymId, Start.AddDays(-1), 90, gymKey);

        var free = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => w.Sessions.StartGradeSessionAsync(key));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => w.Sessions.StartGymSessionAsync(gymId, gymKey));

        Assert.StartsWith(SessionService.ReusedRequestIdMessage, free.Message);
        Assert.Null(await w.Sessions.GetActiveSessionAsync());
    }

    [Fact]
    public async Task TheRoute_TakesAStartWithItsOffsetOnly_AndStoresTheInstant()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var (gymId, _) = await GymKit.GymAsync(w.Harness);
        var api = new MeGradeSessionsController(w.Sessions, w.Progression);

        // 16:00 in Berlin is 15:00 UTC, three hours before the world's evening.
        var added = Ok<PastSessionResponse>(await api.AddPast(new PastSessionRequest { StartedAt = "2026-03-10T16:00:00+01:00", Minutes = 90 }));
        var inGym = Ok<PastSessionResponse>(await api.AddPast(new PastSessionRequest { GymId = gymId, StartedAt = "2026-03-09T15:00:00Z", Minutes = 60 }));

        Assert.Equal((Start, (DateTimeOffset?)Start.AddMinutes(90), "none"), (added.Session.StartedAt, added.Session.EndedAt, added.Session.Place));
        Assert.Equal(TimeSpan.Zero, (await w.SessionAsync(added.Session.Id)).StartedAt.Offset);
        Assert.Equal((90, added.Activity!.Id), (added.Activity.DurationMinutes, (await w.SessionAsync(added.Session.Id)).ActivityId!.Value));
        Assert.Equal(("gym", (Guid?)gymId), (inGym.Session.Place, inGym.Session.GymId));

        foreach (var noOffset in new[] { "2026-03-10T15:00:00", "2026-03-10 15:00", "2026-03-10", "yesterday", null })
        {
            Refused(await api.AddPast(new PastSessionRequest { StartedAt = noOffset, Minutes = 90 }), 400, PastSessionRequest.StartMessage);
        }

        Refused(await api.AddPast(null), 400);
        Refused(await api.AddPast(new PastSessionRequest { StartedAt = "2026-03-10T15:00:00Z" }), 400, PastSessionRequest.MinutesMessage);
        Refused(await api.AddPast(new PastSessionRequest { StartedAt = "2026-03-10T15:00:00Z", Minutes = 5 }), 400, SessionService.PastLengthMessage);
        Refused(await api.AddPast(new PastSessionRequest { StartedAt = "2026-03-10T15:00:00Z", Minutes = 60, ClientRequestId = Guid.Empty }), 400, ClientRequestIds.EmptyMessage);
        Refused(await api.AddPast(new PastSessionRequest { GymId = Guid.NewGuid(), StartedAt = "2026-03-10T15:00:00Z", Minutes = 60 }), 404, GymService.NotFoundMessage);
        Assert.Equal(2, (await w.ActivitiesAsync()).Count);
    }

    [Fact]
    public async Task AReplayKey_AnswersTheSessionItMade_AlsoOnceTheGymIsHidden_AndBelongsToOneSession()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var (gymId, _) = await GymKit.GymAsync(w.Harness);
        var (key, gymKey, liveKey) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());

        var first = await w.Sessions.AddPastSessionAsync(null, Start, 90, key);
        var again = await w.Sessions.AddPastSessionAsync(null, Start, 90, key);
        var inGym = await w.Sessions.AddPastSessionAsync(gymId, Start.AddDays(-1), 60, gymKey);
        await GymKit.HideAsync(w.Harness, gymId);
        var live = await w.Sessions.StartGradeSessionAsync(liveKey);

        Assert.Equal((first.Id, first.ActivityId), (again.Id, again.ActivityId));
        Assert.Equal(inGym.Id, (await w.Sessions.AddPastSessionAsync(gymId, Start.AddDays(-1), 60, gymKey)).Id);
        await Assert.ThrowsAsync<InvalidOperationException>(() => w.Sessions.AddPastSessionAsync(gymId, Start.AddDays(-2), 60, Guid.NewGuid()));
        var reused = await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => w.Sessions.AddPastSessionAsync(gymId, Start, 90, key));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => w.Sessions.AddPastSessionAsync(null, Start, 90, liveKey));
        Assert.StartsWith(SessionService.ReusedRequestIdMessage, reused.Message);
        Assert.Null((await w.SessionAsync(live.Id)).EndedAt);
        await using var db = w.Harness.CreateContext();
        Assert.Equal(3, await db.ClimbingSessions.CountAsync());
        Assert.Equal(2, await db.Activities.CountAsync());
    }

    [Fact]
    public async Task TheKeyOfALiveSession_AnswersNoPastOne_AlsoOnceItEndedInTheHistory()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var key = Guid.NewGuid();
        var live = await w.Sessions.StartGradeSessionAsync(key);
        w.After(TimeSpan.FromHours(1));
        await w.Sessions.EndSessionAsync();

        Assert.NotNull((await w.SessionAsync(live.Id)).ActivityId);
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => w.Sessions.AddPastSessionAsync(null, Start, 90, key));
    }

    [Fact]
    public async Task AClimbOfAPastSession_IsLoggedAtItsStart_OrAtATimeInsideIt_AndBelongsToItsActivity()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var (gymId, _) = await GymKit.GymAsync(w.Harness);
        var ascents = GymKit.AscentsAs(w.Harness, w.Harness.Owner);
        var free = await w.Sessions.AddPastSessionAsync(null, Start, 90);
        var inGym = await w.Sessions.AddPastSessionAsync(gymId, Start.AddDays(-1), 60);

        var atStart = await ascents.LogAsync(null, "6B", AttemptType.Send, sessionId: free.Id);
        var inside = await ascents.LogAsync(null, "6B", AttemptType.Flash, Start.AddMinutes(90), sessionId: free.Id);
        var gymClimb = await ascents.LogAsync(gymId, "6A", AttemptType.Send, sessionId: inGym.Id);

        Assert.Equal((Start, free.ActivityId, true), (atStart.LoggedAt, atStart.ActivityId, atStart.WithoutGym));
        Assert.Equal((Start.AddMinutes(90), free.ActivityId), (inside.LoggedAt, inside.ActivityId));
        Assert.Equal((Start.AddDays(-1), inGym.ActivityId, (Guid?)gymId), (gymClimb.LoggedAt, gymClimb.ActivityId, gymClimb.GymId));
        foreach (var outside in new[] { Start.AddSeconds(-1), Start.AddMinutes(91) })
        {
            var refused = await Assert.ThrowsAsync<UserFacingException>(() => ascents.LogAsync(null, "6B", AttemptType.Send, outside, sessionId: free.Id));
            Assert.Equal(GymAscentService.OutsideSessionMessage, refused.Message);
        }

        var activity = (await w.ActivitiesAsync())[1];
        Assert.Equal((free.ActivityId!.Value, 90, Start, Start.AddMinutes(90)), (activity.Id, ActivityDuration.Minutes(activity), activity.StartedAt, activity.LastEventAt));
        Assert.Equal(2, (await w.ActivitiesAsync()).Count);
    }

    [Fact]
    public async Task AClimb_NamesOnlyTheCallersOwnEndedSessionInTheSamePlace()
    {
        using var w = await SessionHistoryWorld.CreateAsync();
        var (gymId, _) = await GymKit.GymAsync(w.Harness);
        var kim = await GymKit.AccountAsync(w.Harness, "kim");
        var ascents = GymKit.AscentsAs(w.Harness, w.Harness.Owner);
        var kims = await GymKit.SessionsAs(w.Harness, kim, w.Clock).AddPastSessionAsync(null, Start, 90);
        var inGym = await w.Sessions.AddPastSessionAsync(gymId, Start, 90);
        var free = await w.Sessions.AddPastSessionAsync(null, Start.AddDays(-1), 90);
        var live = await w.Sessions.StartGradeSessionAsync();

        foreach (var (place, sessionId) in new (Guid?, Guid)[] { (null, kims.Id), (null, inGym.Id), (gymId, free.Id), (null, live.Id), (null, Guid.NewGuid()) })
        {
            var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => ascents.LogAsync(place, "6B", AttemptType.Send, sessionId: sessionId));
            Assert.Equal(GymAscentService.SessionMessage, refused.Message);
        }

        Assert.Empty((await ascents.ListMineAsync(null, 0, 20)).Ascents);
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
