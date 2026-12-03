// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Services.Health;

/// <summary>Which workout spans an activity can take. The phone matches; this only refuses what cannot be right.</summary>
public static class HealthTimeLimits
{
    public static readonly TimeSpan Shortest = TimeSpan.FromMinutes(1);

    public static readonly TimeSpan Longest = TimeSpan.FromHours(24);

    /// <summary>How far from the logged items a workout may lie: a gym import knows only its date.</summary>
    public static readonly TimeSpan Reach = TimeSpan.FromHours(24);

    /// <summary>A phone's clock may run this far ahead.</summary>
    public static readonly TimeSpan ClockSkew = TimeSpan.FromMinutes(5);

    public static bool Allows(Activity activity, DateTimeOffset start, DateTimeOffset end, DateTimeOffset now)
    {
        var length = end - start;
        if (length < Shortest || length > Longest || end > now + ClockSkew)
        {
            return false;
        }

        return start <= activity.LastEventAt + Reach && end >= activity.StartedAt - Reach;
    }
}
