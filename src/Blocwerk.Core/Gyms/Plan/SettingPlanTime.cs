// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Gyms.Plan;

/// <summary>What a day of a setting plan means in the gym's time zone.</summary>
public static class SettingPlanTime
{
    /// <summary>When the boulders go on the day: early, so whoever logs after midnight still finds them.</summary>
    public static readonly TimeOnly ResetAt = new(5, 0);

    /// <summary>From when the gym's admins are told, the day before.</summary>
    public static readonly TimeOnly NoticeFrom = new(9, 0);

    /// <summary>The finishing time of a gym that has set none.</summary>
    public static readonly TimeOnly UsualFinishBy = new(18, 0);

    /// <summary>The zone by its IANA name, or null for a name the server does not know.</summary>
    public static TimeZoneInfo? Zone(string? id) =>
        id is { Length: > 0 and <= 64 } && TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone) && zone.HasIanaId ? zone : null;

    /// <summary>The day and time on the gym's clock.</summary>
    public static DateTime Local(DateTimeOffset now, TimeZoneInfo zone) => TimeZoneInfo.ConvertTime(now, zone).DateTime;

    /// <summary>The moment a day's reset is due. A clock that skips it that night is an hour on.</summary>
    public static DateTimeOffset ResetMoment(DateOnly day, TimeZoneInfo zone)
    {
        var local = day.ToDateTime(ResetAt, DateTimeKind.Unspecified);
        while (zone.IsInvalidTime(local))
        {
            local = local.AddHours(1);
        }

        return new DateTimeOffset(TimeZoneInfo.ConvertTimeToUtc(local, zone), TimeSpan.Zero);
    }
}
