// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Helpers;

/// <summary>How long an activity counts.</summary>
public static class ActivityDuration
{
    /// <summary>A gym import (TopLogger) carries only a date, no intra-session times, so without a manual
    /// override it defaults to a typical session length instead of a meaningless 0.</summary>
    private const int DefaultExternalSessionMinutes = 90;

    /// <summary>The typed length, else Apple Health's or an ended session's start to end (items logged outside add
    /// nothing), else 90 for a gym import, else the span of the logged items.</summary>
    public static int Minutes(Activity activity)
    {
        if (activity.DurationMinutes is { } typed)
        {
            return typed;
        }

        var times = ActivityTimes.Of(activity);
        if (times.Source == ActivityTimeSource.Events && activity.ExternalGymId is not null)
        {
            return DefaultExternalSessionMinutes;
        }

        return Math.Max(0, (int)Math.Round((times.End - times.Start).TotalMinutes));
    }
}
