// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.Projects;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>
/// The day shown beside an attempt's activity row (<see cref="ClimbDay"/>): a climb logged at a picked date shows the
/// picked day to every viewer, a tap logged later shows its moment in the viewer's time zone. On the web row and through
/// the device API, from what the writers store.
/// </summary>
public sealed class ClimbDayTests
{
    private static readonly TimeZoneInfo Berlin = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin");
    private static readonly TimeZoneInfo LosAngeles = TimeZoneInfo.FindSystemTimeZoneById("America/Los_Angeles");

    [Theory]
    [InlineData(23, 30, 1)] // 23:30 on 1 Dec, as picked
    [InlineData(0, 15, 2)]  // 00:15 on 2 Dec, as picked
    public void AClimbLoggedAtAPickedDate_ShowsThePickedDay_ToEveryViewer(int hour, int minute, int day)
    {
        // The card stores the picked wall-clock time at offset zero, whatever the climber's zone.
        var picked = new DateTimeOffset(2026, 12, day, hour, minute, 0, TimeSpan.Zero);
        var entry = Entry(loggedAt: new DateTimeOffset(2026, 12, 10, 18, 0, 0, TimeSpan.Zero), climbedAt: picked, wallClock: true);

        var shown = ClimbDay.Of(entry);

        // One calendar day and no moment: nothing a viewer's zone could shift. Read as a moment, the same value would
        // be another day for one of these two viewers.
        Assert.Equal(new ClimbDay(new DateOnly(2026, 12, day), null), shown);
        Assert.NotEqual(DayIn(Berlin, picked), DayIn(LosAngeles, picked));
    }

    [Theory]
    [InlineData(22, 59, 58)] // 23:59:58 in Berlin
    [InlineData(22, 59, 59)] // 23:59:59 in Berlin
    public void ATapJustBeforeMidnight_ShowsItsOwnDay_WhenTheLogCrossesMidnight(int hour, int minute, int second)
    {
        var tap = new DateTimeOffset(2026, 12, 19, hour, minute, second, TimeSpan.Zero);

        var day = ClimbDay.Of(Entry(loggedAt: tap.AddSeconds(2), climbedAt: tap, wallClock: false));

        Assert.Equal(new ClimbDay(null, tap), day);
        Assert.Equal(19, DayIn(Berlin, day!.Value.Instant!.Value).Day);
        Assert.Equal(20, DayIn(Berlin, tap.AddSeconds(2)).Day);
    }

    [Theory]
    [InlineData(22, 59, 50)] // both before midnight in Berlin
    [InlineData(23, 0, 3)]   // both after it
    [InlineData(18, 32, 0)]
    public void ATapLoggedRightAway_NeedsNoDateBesideTheRowsOwnTime(int hour, int minute, int second)
    {
        var tap = new DateTimeOffset(2026, 12, 19, hour, minute, second, TimeSpan.Zero);

        Assert.Null(ClimbDay.Of(Entry(loggedAt: tap.AddSeconds(2), climbedAt: tap, wallClock: false)));
    }

    [Fact]
    public void AClimbPickedForToday_ShowsThePickedDay()
    {
        // The picked clock time says nothing about the moment, so it is never compared with the row's time.
        var picked = new DateTimeOffset(2026, 12, 20, 0, 5, 0, TimeSpan.Zero);

        var day = ClimbDay.Of(Entry(loggedAt: picked.AddMinutes(1), climbedAt: picked, wallClock: true));

        Assert.Equal(new ClimbDay(new DateOnly(2026, 12, 20), null), day);
    }

    [Fact]
    public void AnOfflineTapDeliveredHoursLater_ShowsItsMoment_ForTheViewersOwnZone()
    {
        var tap = new DateTimeOffset(2026, 12, 19, 23, 30, 0, TimeSpan.Zero); // 00:30 on the 20th in Berlin
        var shown = ClimbDay.Of(Entry(loggedAt: tap.AddHours(7), climbedAt: tap, wallClock: false));

        Assert.Equal(new ClimbDay(null, tap), shown);
        Assert.Equal(new DateOnly(2026, 12, 20), DayIn(Berlin, shown!.Value.Instant!.Value));
        Assert.Equal(new DateOnly(2026, 12, 19), DayIn(LosAngeles, shown.Value.Instant!.Value));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void OldRowsRetainTheLegacyUtcDayRule(bool differentDay)
    {
        var climbed = new DateTimeOffset(2026, 12, 1, 23, 30, 0, TimeSpan.Zero);
        var logged = climbed.AddMinutes(differentDay ? 60 : 10);
        var shown = ClimbDay.Of(Entry(logged, climbed, wallClock: null));
        Assert.Equal(differentDay ? new ClimbDay(new DateOnly(2026, 12, 1), null) : (ClimbDay?)null, shown);
    }

    [Fact]
    public void AnOldRowWithoutItsAttempt_ShowsNoDate() =>
        Assert.Null(ClimbDay.Of(new ActivityLogEntry { Type = ActivityType.AttemptLogged, Timestamp = DateTimeOffset.UtcNow }));

    [Fact]
    public async Task TheWriters_StoreHowTheTimeIsToBeRead_AndTheDeviceApiCarriesTheDay()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var boulder = await VisitFixture.SeedBoulderAsync(h, h.WallId);
        var picked = new DateTimeOffset(2026, 12, 2, 0, 15, 0, TimeSpan.Zero);
        var lateTap = DateTimeOffset.UtcNow.AddHours(-7);

        // The web's card, an offline or app tap delivered late (a real instant with its request id), and a tap now.
        var backdated = await h.AttemptService.LogAttemptAsync(boulder, AttemptType.Flash, timestamp: picked, startsSession: false, timeIsWallClock: true);
        var replay = new OfflineActionsController(h.AttemptService, h.FeedbackService, Substitute.For<ICommentService>(), h.CurrentUser);
        Assert.IsType<OkObjectResult>(await replay.LogAttempt(new LogAttemptRequest
        {
            BoulderId = boulder, Type = AttemptType.Send, ClientRequestId = Guid.NewGuid(), Timestamp = lateTap, QueuedForUserId = h.Owner.Id,
        }));
        var late = Assert.Single((await h.AttemptService.GetAttemptsForBoulderAsync(boulder)).Where(a => a.Type == AttemptType.Send));
        var now = await h.AttemptService.LogAttemptAsync(boulder, AttemptType.Attempt, timeIsWallClock: true); // no picked time: a real instant

        Assert.Equal(((bool?)true, (bool?)false, (bool?)false), (backdated.TimeIsWallClock, late.TimeIsWallClock, now.TimeIsWallClock));
        var activity = new ActivityLogService(h.DbContextFactory, h.CurrentUser);
        var rows = Assert.IsType<DeviceActivityPage>(Assert.IsType<OkObjectResult>(
            await Controller(h).GetBoulderActivity(h.WallId, boulder, activity, h.BoulderService)).Value).Items;
        var byAttempt = rows.ToDictionary(r => r.AttemptId!.Value);
        Assert.Equal(("2026-12-02", (DateTimeOffset?)null), (byAttempt[backdated.Id].ClimbedOn, byAttempt[backdated.Id].ClimbedAt));
        Assert.Equal(((string?)null, (DateTimeOffset?)lateTap), (byAttempt[late.Id].ClimbedOn, byAttempt[late.Id].ClimbedAt));
        Assert.Null(byAttempt[now.Id].ClimbedOn); // the row's own time says it

        // Not for a guest of the wall: the rule of who gets the date at all stays.
        h.ActingUser = await h.AddMemberAsync("guest@test", WallRole.Guest);
        var forGuest = Assert.IsType<DeviceActivityPage>(Assert.IsType<OkObjectResult>(
            await Controller(h).GetBoulderActivity(h.WallId, boulder, activity, h.BoulderService)).Value).Items;
        Assert.All(forGuest, r => Assert.Equal(((string?)null, (DateTimeOffset?)null), (r.ClimbedOn, r.ClimbedAt)));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [InlineData(null)]
    public async Task DeviceWriterPreservesPickedClockTimeAndAcceptsOldClients(bool? picked)
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var boulder = await VisitFixture.SeedBoulderAsync(h, h.WallId);
        var time = new DateTimeOffset(2026, 12, 2, 0, 15, 0, TimeSpan.FromHours(1));
        var request = new LogAttemptApiRequest
        {
            BoulderId = boulder, Type = AttemptType.Send, Timestamp = time, TimeIsWallClock = picked,
        };

        Assert.IsType<OkObjectResult>(await new MeAttemptsController(h.AttemptService).Log(request));

        var row = Assert.Single(await h.AttemptService.GetAttemptsForBoulderAsync(boulder));
        Assert.Equal(picked == true, row.TimeIsWallClock);
        Assert.Equal(picked == true ? new DateTimeOffset(time.DateTime, TimeSpan.Zero) : time.ToUniversalTime(), row.Timestamp);
        Assert.Equal(TimeSpan.Zero, row.Timestamp.Offset);
    }

    private static DeviceWallReadsController Controller(WallTestHarness h) =>
        new(h.DbContextFactory, h.CurrentUser)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext { User = DeviceKeyTestPrincipals.Device() },
            },
        };

    private static ActivityLogEntry Entry(DateTimeOffset loggedAt, DateTimeOffset climbedAt, bool? wallClock) => new()
    {
        Type = ActivityType.AttemptLogged,
        Timestamp = loggedAt,
        Attempt = new Attempt { Timestamp = climbedAt, TimeIsWallClock = wallClock },
    };

    private static DateOnly DayIn(TimeZoneInfo zone, DateTimeOffset instant) =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, zone).DateTime);
}
