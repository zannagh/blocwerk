// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests;

/// <summary>The calendar, the day view, the years and the curve go by the person's own day.</summary>
public sealed class PersonDayStatisticsTests
{
    private const string Denver = "America/Denver";
    private const string Berlin = "Europe/Berlin";

    // Some days ago: the calendar and the curve end today.
    private static readonly DateOnly Day = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(-5);

    [Fact]
    public async Task ATapInTheEvening_IsOnThatDay_InTheCalendarAndTheDayView()
    {
        using var w = await WorldAsync(Denver);
        await ClimbAsync(w, At(Day, 0, 30), wallClock: false); // 17:30 or 18:30 the day before in Denver.

        Assert.Equal([Day.AddDays(-1)], await LitAsync(w));
        Assert.Single((await w.Progression.GetDaySummaryAsync(Day.AddDays(-1))).Boulders);
        Assert.Empty((await w.Progression.GetDaySummaryAsync(Day)).Boulders);
    }

    [Theory]
    [InlineData(Berlin, true)]
    [InlineData(Berlin, null)]
    [InlineData(Denver, true)]
    [InlineData(Denver, null)]
    public async Task APickedOrAnOldClimb_StaysOnItsDay_InEveryZone(string zone, bool? wallClock)
    {
        using var w = await WorldAsync(zone);
        await ClimbAsync(w, At(Day, 23, 30), wallClock);
        await ClimbAsync(w, At(Day, 0, 30), wallClock);

        Assert.Equal([Day], await LitAsync(w));
        Assert.Equal(2, Assert.Single((await w.Progression.GetDaySummaryAsync(Day)).Boulders).AttemptCount);
    }

    [Fact]
    public async Task TheCurve_CountsTraining_OnThePersonsDay_AndOnTheUtcDayForAnybodyElse()
    {
        using var w = await WorldAsync(Denver);
        var other = await w.Harness.AddMemberAsync("other", WallRole.Member);
        await using (var db = w.Harness.CreateContext())
        {
            db.HangboardSessions.Add(new HangboardSession
            {
                UserId = w.Harness.Owner.Id, EdgeSizeMm = 20, Sets = 3, Duration = TimeSpan.FromSeconds(10), Timestamp = At(Day, 0, 30),
            });
            await db.SaveChangesAsync();
        }

        Assert.Equal(Day.AddDays(-1), await TrainedOnAsync(w));

        w.Harness.ActingUser = other;
        Assert.Equal(Day, await TrainedOnAsync(w));
    }

    [Theory]
    [InlineData(Denver)]
    [InlineData("Pacific/Auckland")]
    public async Task TheCurve_CountsAnImport_OnItsDate(string zone)
    {
        using var w = await WorldAsync(zone);
        var stored = At(Day, 0, 0);
        await using (var db = w.Harness.CreateContext())
        {
            var activity = new Activity { UserId = w.Harness.Owner.Id, StartedAt = stored, LastEventAt = stored, DurationMinutes = 40 };
            db.Activities.Add(activity);
            db.ExternalAscents.Add(new ExternalAscent
            {
                UserId = w.Harness.Owner.Id, ExternalId = "t", ClimbName = "Blue", MappedGrade = "6A", Type = AttemptType.Send, Ticked = true,
                LoggedAt = stored, ActivityId = activity.Id,
            });
            await db.SaveChangesAsync();
        }

        var curve = (await w.Progression.GetProgressionForUserAsync(w.Harness.Owner.Id, 14, ProgressionGroupBy.Day)).Buckets;
        Assert.Equal(Day, curve.First(b => b.BoulderScore is not null).Start);
        Assert.Equal(Day, Assert.Single(curve, b => b.VolumeMinutes > 0).Start);
    }

    [Fact]
    public async Task TheYears_StartWithTheOneThePersonClimbedIn()
    {
        using var w = await WorldAsync(Denver);
        await ClimbAsync(w, new DateTimeOffset(2025, 1, 1, 3, 0, 0, TimeSpan.Zero), wallClock: false);

        Assert.Equal(2024, (await w.Progression.GetActivityYearsAsync())[0]);
    }

    private static DateTimeOffset At(DateOnly day, int hour, int minute) => new(day.ToDateTime(new TimeOnly(hour, minute)), TimeSpan.Zero);

    private static async Task<List<DateOnly>> LitAsync(SessionHistoryWorld w) =>
        (await w.Progression.GetActivityGridAsync(weeks: 2)).Where(d => d.Intensity > 0).Select(d => d.Date).ToList();

    private static async Task<DateOnly> TrainedOnAsync(SessionHistoryWorld w)
    {
        var curve = await w.Progression.GetProgressionForUserAsync(w.Harness.Owner.Id, 14, ProgressionGroupBy.Day);
        return Assert.Single(curve.Buckets, b => b.TrainingScore is not null).Start;
    }

    private static async Task<SessionHistoryWorld> WorldAsync(string zone)
    {
        var world = await SessionHistoryWorld.CreateAsync();
        await using var db = world.Harness.CreateContext();
        (await db.Users.SingleAsync(u => u.Id == world.Harness.Owner.Id)).TimeZoneId = zone;
        await db.SaveChangesAsync();
        return world;
    }

    private static async Task ClimbAsync(SessionHistoryWorld w, DateTimeOffset stored, bool? wallClock)
    {
        await using var db = w.Harness.CreateContext();
        db.Attempts.Add(new Attempt
        {
            UserId = w.Harness.Owner.Id, BoulderId = w.BoulderId, Type = AttemptType.Send, Timestamp = stored, TimeIsWallClock = wallClock,
        });
        await db.SaveChangesAsync();
    }
}
