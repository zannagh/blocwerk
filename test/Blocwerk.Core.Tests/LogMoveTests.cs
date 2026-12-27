// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using Blocwerk.Core.Services.Activities;
using Microsoft.EntityFrameworkCore;
using static Blocwerk.Core.Tests.LogMoveKit;

namespace Blocwerk.Core.Tests;

/// <summary>Moving a tick on a home wall to another time: where it goes, and what becomes of the entry it left.</summary>
public sealed class LogMoveTests
{
    [Fact]
    public async Task ToAnotherDay_ItMakesANewEntry_AndTheEmptiedOneGoes_WithItsRecordedSession()
    {
        using var h = new WallTestHarness();
        var boulder = await BoulderAsync(h);
        var session = await SessionAsync(h, Day.AddHours(-1), TimeSpan.FromHours(2), addedAfterwards: false);
        var tick = await TickAsync(h, boulder, Day);
        Assert.Equal(session.ActivityId, tick.ActivityId);
        var to = Day.AddDays(-3);

        var moved = await Service(h, h.Owner).MoveAttemptAsync(tick.Id, At(to));

        Assert.NotNull(moved);
        Assert.True(moved.OldRemoved);
        Assert.Null(moved.SessionId);
        Assert.Equal((Day, false), (moved.From.Stored, moved.From.IsWallClock));
        var stored = await AttemptAsync(h, tick.Id);
        Assert.Equal((to, false, moved.ActivityId), (stored.Timestamp, stored.TimeIsWallClock!.Value, stored.ActivityId!.Value));
        var made = await ActivityAsync(h, moved.ActivityId);
        Assert.Equal((to, to, (Guid?)h.WallId), (made!.StartedAt, made.LastEventAt, made.WallId));
        Assert.Null(await ActivityAsync(h, session.ActivityId!.Value));
        Assert.Equal(0, await SessionCountAsync(h));
        Assert.Equal(
            $"Moved to {Short(to)} at Test Wall. The entry of {Short(Day)} was left empty and is removed; Undo does not bring it back.",
            moved.Message);
    }

    [Theory]
    [InlineData("length")]
    [InlineData("health")]
    [InlineData("effort")]
    [InlineData("rating")]
    public async Task AnEntryTheClimberFilledIn_Stays_Empty(string what)
    {
        using var h = new WallTestHarness();
        var boulder = await BoulderAsync(h);
        var tick = await TickAsync(h, boulder, Day);
        await ChangeActivityAsync(h, tick.ActivityId!.Value, a =>
        {
            a.DurationMinutes = what == "length" ? 60 : null;
            (a.HealthStart, a.HealthEnd) = what == "health" ? (Day, Day.AddHours(1)) : ((DateTimeOffset?)null, (DateTimeOffset?)null);
            a.Effort = what == "effort" ? 5 : null;
            a.SessionRating = what == "rating" ? 3 : null;
        });

        var moved = await Service(h, h.Owner).MoveAttemptAsync(tick.Id, At(Day.AddDays(-3)));

        Assert.False(moved!.OldRemoved);
        Assert.Equal($"Moved to {Short(Day.AddDays(-3))} at Test Wall.", moved.Message);
        Assert.NotNull(await ActivityAsync(h, tick.ActivityId.Value));
    }

    [Theory]
    [InlineData("added afterwards")]
    [InlineData("still running")]
    [InlineData("open for logging")]
    public async Task AnEntryWithASessionInUseOrTyped_Stays(string what)
    {
        using var h = new WallTestHarness();
        var boulder = await BoulderAsync(h);
        var session = await SessionAsync(h, Day.AddHours(-1), TimeSpan.FromHours(2), addedAfterwards: what == "added afterwards");
        await using (var db = h.CreateContext())
        {
            var row = await db.ClimbingSessions.SingleAsync();
            row.EndedAt = what == "still running" ? null : row.EndedAt;
            row.LoggingOpenedAt = what == "open for logging" ? DateTimeOffset.UtcNow : null;
            await db.SaveChangesAsync();
        }

        var tick = await TickAsync(h, boulder, Day);

        var moved = await Service(h, h.Owner).MoveAttemptAsync(tick.Id, At(Day.AddDays(-3)));

        Assert.False(moved!.OldRemoved);
        Assert.NotNull(await ActivityAsync(h, session.ActivityId!.Value));
        Assert.Equal(1, await SessionCountAsync(h));
    }

    [Fact]
    public async Task WithClimbsLeft_TheEntryStays_WithItsTimes()
    {
        using var h = new WallTestHarness();
        var boulder = await BoulderAsync(h);
        var first = await TickAsync(h, boulder, Day);
        var last = await TickAsync(h, boulder, Day.AddHours(1));

        var moved = await Service(h, h.Owner).MoveAttemptAsync(last.Id, At(Day.AddDays(-3)));

        Assert.False(moved!.OldRemoved);
        var left = await ActivityAsync(h, first.ActivityId!.Value);
        Assert.Equal((Day, Day.AddHours(1)), (left!.StartedAt, left.LastEventAt));
    }

    [Fact]
    public async Task IntoTheWindowOfAnEndedSession_ItJoinsThatSession()
    {
        using var h = new WallTestHarness();
        var boulder = await BoulderAsync(h);
        var past = await SessionAsync(h, Day.AddDays(-3).AddHours(-1), TimeSpan.FromHours(2), addedAfterwards: true);
        var tick = await TickAsync(h, boulder, Day);
        var to = Day.AddDays(-3).AddMinutes(30);

        var moved = await Service(h, h.Owner).MoveAttemptAsync(tick.Id, At(to));

        Assert.Equal((past.Id, past.ActivityId!.Value), (moved!.SessionId, moved.ActivityId));
        Assert.Equal(to, (await ActivityAsync(h, past.ActivityId.Value))!.LastEventAt);
        Assert.True(moved.OldRemoved);
    }

    [Fact]
    public async Task NearTheDaysClimbing_ItJoinsIt_WithoutASession()
    {
        using var h = new WallTestHarness();
        var boulder = await BoulderAsync(h);
        var there = await TickAsync(h, boulder, Day.AddDays(-3));
        var tick = await TickAsync(h, boulder, Day);

        var moved = await Service(h, h.Owner).MoveAttemptAsync(tick.Id, At(Day.AddDays(-3).AddHours(2)));

        Assert.Equal((there.ActivityId!.Value, (Guid?)null), (moved!.ActivityId, moved.SessionId));
        Assert.Equal(Day.AddDays(-3).AddHours(2), (await ActivityAsync(h, there.ActivityId.Value))!.LastEventAt);
    }

    [Fact]
    public async Task APickedClockTime_IsStoredAsPicked_AndItsActivityGetsTheInstant()
    {
        using var h = new WallTestHarness();
        var boulder = await BoulderAsync(h);
        await using (var db = h.CreateContext())
        {
            (await db.Users.SingleAsync(u => u.Id == h.Owner.Id)).TimeZoneId = "Asia/Tokyo";
            await db.SaveChangesAsync();
        }

        var tick = await TickAsync(h, boulder, Day);
        var clock = new DateTimeOffset(DateTime.SpecifyKind(Day.AddDays(-3).UtcDateTime.Date.AddHours(19), DateTimeKind.Unspecified), TimeSpan.FromHours(-7));

        var moved = await Service(h, h.Owner).MoveAttemptAsync(tick.Id, new LogTime(clock, true));

        var stored = await AttemptAsync(h, tick.Id);
        Assert.Equal((new DateTimeOffset(clock.DateTime, TimeSpan.Zero), true), (stored.Timestamp, stored.TimeIsWallClock!.Value));
        Assert.Equal((stored.Timestamp, true), (moved!.To.Stored, moved.To.IsWallClock));
        Assert.Equal(new DateTimeOffset(clock.DateTime, TimeSpan.FromHours(9)), (await ActivityAsync(h, moved.ActivityId))!.StartedAt);
    }

    internal static string Short(DateTimeOffset at) =>
        at.UtcDateTime.ToString(at.Year == DateTimeOffset.UtcNow.Year ? "ddd d MMM" : "ddd d MMM yyyy", CultureInfo.InvariantCulture);
}
