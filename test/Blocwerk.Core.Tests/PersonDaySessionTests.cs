// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.Sessions;
using Blocwerk.Core.Services.TopLogger;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>Sessions that start by themselves, activities and their list go by the person's own day.</summary>
public sealed class PersonDaySessionTests
{
    private const string Denver = "America/Denver";
    private const string Berlin = "Europe/Berlin";

    [Fact]
    public async Task ASessionEndedInTheAfternoon_HoldsBack4Hours_ThenTheEveningStartsOne_AlsoPastTheUtcMidnight()
    {
        // From 14:00 to 14:30 in Denver on 10 March; 18:00 there is 00:00 UTC of the 11th, 18:31 is past 4 hours.
        using var w = await WorldAsync(Denver);
        w.Clock.Advance(TimeSpan.FromHours(2));
        await LogAsync(w);
        w.Clock.Advance(TimeSpan.FromMinutes(30));
        await w.Sessions.EndSessionAsync();

        w.Clock.Advance(TimeSpan.FromHours(3.5));
        await LogAsync(w);
        Assert.Null(await w.Sessions.GetActiveSessionAsync());

        w.Clock.Advance(TimeSpan.FromMinutes(31));
        await LogAsync(w);
        Assert.NotNull(await w.Sessions.GetActiveSessionAsync());
    }

    [Theory]
    [InlineData(Berlin, Berlin)]
    [InlineData(Denver, Berlin)]
    public async Task ASessionJustEnded_StaysEnded_PastMidnightAndInAnotherZone_AndTheNextEveningStartsOne(string before, string after)
    {
        // Ended at 22:45 UTC: 23:45 in Berlin, whose next day starts 15 minutes later.
        using var w = await WorldAsync(before);
        w.Clock.Advance(TimeSpan.FromHours(4));
        await LogAsync(w);
        w.Clock.Advance(TimeSpan.FromMinutes(45));
        await w.Sessions.EndSessionAsync();
        await SetZoneAsync(w, after);

        w.Clock.Advance(TimeSpan.FromMinutes(30));
        await LogAsync(w);
        Assert.Null(await w.Sessions.GetActiveSessionAsync());

        w.Clock.Advance(TimeSpan.FromHours(19));
        await LogAsync(w);
        Assert.NotNull(await w.Sessions.GetActiveSessionAsync());
    }

    [Fact]
    public async Task AnEvening_IsOneActivity_PastTheUtcMidnight()
    {
        using var w = await WorldAsync(Denver);
        var before = await w.LogAsync(new DateTimeOffset(2026, 3, 10, 23, 30, 0, TimeSpan.Zero));
        var after = await w.LogAsync(new DateTimeOffset(2026, 3, 11, 0, 30, 0, TimeSpan.Zero));

        Assert.Equal(before, after);
    }

    [Fact]
    public async Task TheList_SaysThePersonsDay()
    {
        using var w = await WorldAsync(Denver);
        var day = DateTimeOffset.UtcNow.UtcDateTime.Date.AddDays(-3);
        await LogAsync(w, new DateTimeOffset(day, TimeSpan.Zero).AddMinutes(30)); // The evening before in Denver.

        Assert.Equal(DateOnly.FromDateTime(day.AddDays(-1)), Assert.Single(await w.Progression.GetActivitiesAsync()).Date);
    }

    [Theory]
    [InlineData(Denver, 0)]
    [InlineData("Pacific/Auckland", 0)]
    [InlineData(Denver, 6)] // Midnight in Denver itself.
    [InlineData(Berlin, -2)] // Midnight in Berlin itself.
    public async Task AnImport_StaysOnItsDate_WhateverTheZone(string zone, int hoursFromUtcMidnight)
    {
        using var w = await WorldAsync(zone);
        var day = DateTimeOffset.UtcNow.UtcDateTime.Date.AddDays(-3);
        await StoreAsync(w, new DateTimeOffset(day, TimeSpan.Zero).AddHours(hoursFromUtcMidnight), imported: true);

        Assert.Equal(DateOnly.FromDateTime(day), Assert.Single(await w.Progression.GetActivitiesAsync()).Date);
    }

    [Theory]
    [InlineData(Denver)]
    [InlineData("Pacific/Auckland")]
    public async Task AnOldPickedClimb_StaysOnTheDatePicked(string zone)
    {
        using var w = await WorldAsync(zone);
        var day = DateTimeOffset.UtcNow.UtcDateTime.Date.AddDays(-3);

        // As such a climb was stored before zones were known: the picked clock time also as the activity's start.
        await StoreAsync(w, new DateTimeOffset(day, TimeSpan.Zero).AddMinutes(5), imported: false);

        Assert.Equal(DateOnly.FromDateTime(day), Assert.Single(await w.Progression.GetActivitiesAsync()).Date);
    }

    [Theory]
    [InlineData(Denver, true)]
    [InlineData(Denver, false)]
    [InlineData("Pacific/Auckland", true)]
    [InlineData("Pacific/Auckland", false)]
    public async Task ThePageOfAClimbWithAMereDate_SaysTheDayOfTheList_AndNoTime(string zone, bool imported)
    {
        using var w = await WorldAsync(zone);
        var day = DateTimeOffset.UtcNow.UtcDateTime.Date.AddDays(-3);
        await StoreAsync(w, new DateTimeOffset(day, TimeSpan.Zero).AddMinutes(imported ? 0 : 5), imported, wallClock: null);

        var listed = Assert.Single(await w.Progression.GetActivitiesAsync());
        var page = await w.Progression.GetActivityAsync(listed.Id);
        Assert.Equal((DateOnly.FromDateTime(day), listed.Date, false, null), (page!.Date, page.Date, page.HasStartTime, page.PickedStart));
    }

    [Theory]
    [InlineData(Denver, 2, -1)]
    [InlineData("Pacific/Auckland", 20, 1)]
    [InlineData(Berlin, 12, 0)]
    public async Task AnOldTap_KeepsItsTime_AndHasTheDayOfItsPlace_InListPageAndStatistics(string zone, int utcHour, int dayOff)
    {
        using var w = await WorldAsync(zone);
        var day = DateTimeOffset.UtcNow.UtcDateTime.Date.AddDays(-3);
        await StoreAsync(w, new DateTimeOffset(day, TimeSpan.Zero).AddHours(utcHour).AddMilliseconds(17), imported: false, wallClock: null);

        var listed = Assert.Single(await w.Progression.GetActivitiesAsync());
        var page = await w.Progression.GetActivityAsync(listed.Id);
        var expected = DateOnly.FromDateTime(day.AddDays(dayOff));
        Assert.Equal((expected, expected, true), (listed.Date, page!.Date, page.HasStartTime));
        Assert.Single((await w.Progression.GetDaySummaryAsync(expected)).Boulders);
    }

    [Fact]
    public async Task ThePageOfATap_SaysWhenItStarted()
    {
        using var w = await WorldAsync(Denver);
        var day = DateTimeOffset.UtcNow.UtcDateTime.Date.AddDays(-3);
        await LogAsync(w, new DateTimeOffset(day, TimeSpan.Zero).AddMinutes(30));

        var listed = Assert.Single(await w.Progression.GetActivitiesAsync());
        var page = await w.Progression.GetActivityAsync(listed.Id);
        Assert.Equal((listed.Date, true, null), (page!.Date, page.HasStartTime, page.PickedStart));
        Assert.Equal(DateOnly.FromDateTime(day.AddDays(-1)), page.Date);
    }

    // Stored by 1.7: the activity's start is the picked time taken for UTC.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ThePageOfAPickedTime_SaysThatTime_AlsoWhenItWasStoredBefore(bool storedBefore)
    {
        using var w = await WorldAsync(Denver);
        var day = DateTimeOffset.UtcNow.UtcDateTime.Date.AddDays(-3);
        var at = new DateTimeOffset(day, TimeSpan.Zero).AddMinutes(30);
        await (storedBefore ? StoreAsync(w, at, imported: false) : LogAsync(w, at, wallClock: true, type: AttemptType.Flash));

        var listed = Assert.Single(await w.Progression.GetActivitiesAsync());
        var page = await w.Progression.GetActivityAsync(listed.Id);
        Assert.Equal((DateOnly.FromDateTime(day), false, new TimeOnly(0, 30)), (page!.Date, page.HasStartTime, page.PickedStart!.Value));
    }

    [Fact]
    public async Task TheOwnMidnight_StartsANewActivity()
    {
        using var w = await WorldAsync(Berlin);
        var before = await w.LogAsync(new DateTimeOffset(2026, 3, 10, 22, 30, 0, TimeSpan.Zero));
        var after = await w.LogAsync(new DateTimeOffset(2026, 3, 10, 23, 30, 0, TimeSpan.Zero));

        Assert.NotEqual(before, after);
    }

    [Fact]
    public async Task APickedTime_JoinsTheTapsOfThatHour_AndIsStoredAsPicked()
    {
        // 18:00 on the clock in Denver is midnight UTC in summer, six hours from what is stored for the picked one.
        using var w = await WorldAsync(Denver);
        var tap = new DateTimeOffset(2026, 7, 11, 0, 0, 0, TimeSpan.Zero);
        var picked = new DateTimeOffset(2026, 7, 10, 18, 30, 0, TimeSpan.Zero);
        await LogAsync(w, tap);

        var backdated = await LogAsync(w, picked, wallClock: true, type: AttemptType.Flash);

        await using var db = w.Harness.CreateContext();
        var activity = await db.Activities.SingleAsync();
        Assert.Equal((picked, activity.Id), (backdated.Timestamp, backdated.ActivityId));
        Assert.Equal((tap, tap.AddMinutes(30)), (activity.StartedAt, activity.LastEventAt));
    }

    [Fact]
    public async Task AnImportOfTheNextDay_DoesNotJoinTheEveningBefore()
    {
        // 18:00 on 10 July in Denver is the UTC midnight that also stands for an import's mere date, the 11th.
        using var w = await WorldAsync(Denver);
        var midnight = new DateTimeOffset(2026, 7, 11, 0, 0, 0, TimeSpan.Zero);
        var tap = await LogAsync(w, midnight);

        await ImportAsync(w, midnight);

        await using var db = w.Harness.CreateContext();
        var imported = await db.ExternalAscents.SingleAsync();
        Assert.Equal(midnight, imported.LoggedAt);
        Assert.NotEqual(tap.ActivityId, imported.ActivityId);
        Assert.Equal(midnight.AddHours(6), (await db.Activities.SingleAsync(x => x.Id == imported.ActivityId)).StartedAt);
    }

    private static async Task ImportAsync(SessionHistoryWorld w, DateTimeOffset at)
    {
        var owner = w.Harness.Owner.Id;
        await using (var db = w.Harness.CreateContext())
        {
            db.TopLoggerConnections.Add(new TopLoggerConnection { UserId = owner, AccessTokenProtected = "a", RefreshTokenProtected = "r" });
            await db.SaveChangesAsync();
        }

        var api = Substitute.For<ITopLoggerApiClient>();
        api.GetTicksAsync(default, default, default).ReturnsForAnyArgs(
            [new TopLoggerTick("t", "c", "Blue", null, "g", "Gym", null, at, null, 1, true, true, null, "6A", "6A")]);
        var import = new TopLoggerImportService(
            w.Harness.DbContextFactory,
            api,
            Substitute.For<ITopLoggerTokenStore>(),
            NullLogger<TopLoggerImportService>.Instance,
            new TopLoggerSettings { Mode = TopLoggerMode.On });
        var result = await import.SyncAsync(owner);
        Assert.Equal((true, 1), (result.Success, result.Imported));
    }

    private static async Task StoreAsync(SessionHistoryWorld w, DateTimeOffset at, bool imported, bool? wallClock = true)
    {
        var owner = w.Harness.Owner.Id;
        await using var db = w.Harness.CreateContext();
        var activity = new Activity { UserId = owner, StartedAt = at, LastEventAt = at };
        db.Activities.Add(activity);
        if (imported)
        {
            db.ExternalAscents.Add(new ExternalAscent { UserId = owner, ExternalId = "t", ClimbName = "Blue", LoggedAt = at, ActivityId = activity.Id });
        }
        else
        {
            db.Attempts.Add(new Attempt
            {
                UserId = owner, BoulderId = w.BoulderId, Type = AttemptType.Send, Timestamp = at, TimeIsWallClock = wallClock, ActivityId = activity.Id,
            });
        }

        await db.SaveChangesAsync();
    }

    private static async Task<SessionHistoryWorld> WorldAsync(string zone)
    {
        var world = await SessionHistoryWorld.CreateAsync();
        await SetZoneAsync(world, zone);
        return world;
    }

    private static async Task SetZoneAsync(SessionHistoryWorld w, string zone)
    {
        await using var db = w.Harness.CreateContext();
        (await db.Users.SingleAsync(u => u.Id == w.Harness.Owner.Id)).TimeZoneId = zone;
        await db.SaveChangesAsync();
    }

    private static Task<Attempt> LogAsync(
        SessionHistoryWorld w, DateTimeOffset? at = null, bool wallClock = false, AttemptType type = AttemptType.Send)
    {
        var start = new SessionAutoStart(w.Harness.DbContextFactory, NullLogger<SessionAutoStart>.Instance, clock: w.Clock);
        return new AttemptService(
                w.Harness.DbContextFactory, w.Harness.CurrentUser, NullLogger<AttemptService>.Instance, sessionAutoStart: start)
            .LogAttemptAsync(w.BoulderId, type, timestamp: at ?? w.Clock.GetUtcNow(), startsSession: at is null, timeIsWallClock: wallClock);
    }
}
