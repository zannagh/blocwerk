// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using Blocwerk.Core.Helpers;

namespace Blocwerk.Core.Tests;

/// <summary>
/// A person's day in their own zone: which one an instant falls on, and its bounds on the days the clocks change.
/// </summary>
public sealed class PersonDayTests
{
    [Theory]
    [InlineData("America/Denver", "2026-12-22T00:30:00Z", "2026-12-21")]
    [InlineData("America/Denver", "2026-12-22T07:00:00Z", "2026-12-22")]
    [InlineData("Europe/Berlin", "2026-12-21T23:30:00Z", "2026-12-22")]
    [InlineData("Pacific/Auckland", "2026-12-31T11:00:00Z", "2027-01-01")]
    [InlineData(null, "2026-12-21T23:30:00Z", "2026-12-21")]
    public void AnInstant_FallsOnThePersonsDay(string? zone, string instant, string day)
    {
        Assert.Equal(Day(day), PersonDay.Of(Instant(instant), PersonDay.Zone(zone)));
    }

    // The clocks change in the night in Berlin, at midnight itself in Santiago (skipped) and Havana (twice).
    [Theory]
    [InlineData("Europe/Berlin", "2026-12-22", "2026-12-21T23:00:00Z", 24)]
    [InlineData("Europe/Berlin", "2026-03-29", "2026-03-28T23:00:00Z", 23)]
    [InlineData("Europe/Berlin", "2026-10-25", "2026-10-24T22:00:00Z", 25)]
    [InlineData("America/Santiago", "2025-09-07", "2025-09-07T04:00:00Z", 23)]
    [InlineData("America/Havana", "2025-11-02", "2025-11-02T04:00:00Z", 25)]
    [InlineData(null, "2026-03-29", "2026-03-29T00:00:00Z", 24)]
    public void ADay_StartsAtItsFirstInstant_AndLastsAsLongAsItDoes(string? zone, string day, string start, int hours)
    {
        var from = PersonDay.Start(Day(day), PersonDay.Zone(zone));
        var until = PersonDay.End(Day(day), PersonDay.Zone(zone));

        Assert.Equal(Instant(start), from);
        Assert.Equal(TimeSpan.Zero, from.Offset);
        Assert.Equal(TimeSpan.FromHours(hours), until - from);
    }

    // 02:30 is skipped in Berlin on 29 March and comes twice on 25 October.
    [Theory]
    [InlineData("Europe/Berlin", "2026-12-22T18:00:00", "2026-12-22T17:00:00Z")]
    [InlineData("America/Denver", "2026-12-22T18:00:00", "2026-12-23T01:00:00Z")]
    [InlineData("Europe/Berlin", "2026-03-29T02:30:00", "2026-03-29T01:30:00Z")]
    [InlineData("Europe/Berlin", "2026-10-25T02:30:00", "2026-10-25T00:30:00Z")]
    [InlineData(null, "2026-12-22T18:00:00", "2026-12-22T18:00:00Z")]
    public void APickedTime_IsTheInstantThePersonsClockShowedIt(string? zone, string clock, string instant)
    {
        var at = PersonDay.At(DateTime.Parse(clock, CultureInfo.InvariantCulture), PersonDay.Zone(zone));

        Assert.Equal(Instant(instant), at);
        Assert.Equal(TimeSpan.Zero, at.Offset);
    }

    [Theory]
    [InlineData("America/Santiago", 2025)]
    [InlineData("America/Havana", 2025)]
    [InlineData("Europe/Berlin", 2026)]
    [InlineData("Australia/Lord_Howe", 2026)]
    public void EveryInstantOfAYear_IsInsideItsOwnDay(string zoneId, int year)
    {
        var zone = PersonDay.Zone(zoneId);
        for (var at = new DateTimeOffset(year, 1, 1, 0, 0, 0, TimeSpan.Zero); at.Year == year; at = at.AddMinutes(30))
        {
            var day = PersonDay.Of(at, zone);
            Assert.InRange(at, PersonDay.Start(day, zone), PersonDay.End(day, zone).AddTicks(-1));
        }
    }

    [Theory]
    [InlineData("Europe/Berlin", true)]
    [InlineData("UTC", true)]
    [InlineData("Mars/Olympus_Mons", false)]
    [InlineData("W. Europe Standard Time", false)]
    [InlineData("../../etc/passwd", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void OnlyAKnownZoneName_IsAZone_AndEverythingElseReadsAsUtc(string? zoneId, bool known)
    {
        Assert.Equal(known, PersonDay.IsZone(zoneId));
        if (!known)
        {
            Assert.Equal(TimeZoneInfo.Utc, PersonDay.Zone(zoneId));
        }
    }

    private static DateOnly Day(string day) => DateOnly.ParseExact(day, "yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static DateTimeOffset Instant(string instant) => DateTimeOffset.Parse(instant, CultureInfo.InvariantCulture);
}
