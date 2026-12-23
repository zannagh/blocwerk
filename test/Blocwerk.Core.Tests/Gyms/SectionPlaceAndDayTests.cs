// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>A climb in a gym's section with a picked time, a mere date or a tap: place and day together.</summary>
public class SectionPlaceAndDayTests
{
    [Theory]
    [InlineData("America/Denver", "picked")]
    [InlineData("Pacific/Auckland", "picked")]
    [InlineData("America/Denver", "date")]
    [InlineData("Pacific/Auckland", "date")]
    [InlineData("America/Denver", "tap")]
    public async Task ActivityKeepsPlaceAndDay(string zone, string kind)
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var climber = await GymKit.AccountAsync(h, "climber");
        await using (var db = h.CreateContext())
        {
            await db.Users.Where(u => u.Id == climber.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.TimeZoneId, zone));
        }

        climber.TimeZoneId = zone;
        var day = DateTimeOffset.UtcNow.UtcDateTime.Date.AddDays(-3);
        var at = new DateTimeOffset(day, TimeSpan.Zero).AddMinutes(30);
        await new ClimberKit(h, climber).Attempts.LogAttemptAsync(w.BoulderId, AttemptType.Send, timestamp: at, timeIsWallClock: kind != "tap");
        if (kind == "date")
        {
            await using var db = h.CreateContext();
            await db.Attempts.IgnoreQueryFilters().ExecuteUpdateAsync(s => s.SetProperty(a => a.TimeIsWallClock, (bool?)null));
        }

        var current = Substitute.For<ICurrentUserService>();
        current.GetCurrentUserAsync().Returns(climber);
        var service = new ProgressionService(h.DbContextFactory, current, h.WallService, NullLogger<ProgressionService>.Instance);
        var row = Assert.Single(await service.GetActivitiesAsync());
        var page = (await service.GetActivityAsync(row.Id))!;
        var expected = DateOnly.FromDateTime(kind == "tap" ? day.AddDays(-1) : day);
        Assert.Equal(("Blockhaus, Cave", "Blockhaus, Cave"), (row.WallName, page.WallName));
        Assert.Equal((expected, expected), (row.Date, page.Date));
        Assert.Equal((kind == "tap", kind == "picked" ? new TimeOnly(0, 30) : (TimeOnly?)null), (page.HasStartTime, page.PickedStart));
    }
}
