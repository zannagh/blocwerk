// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Helpers;

/// <summary>
/// Which start and end an activity has: Apple Health's, else an ended session's, else the logged items'. Health times
/// are for their owner only: whatever somebody else is shown passes <c>withHealth: false</c>.
/// </summary>
public static class ActivityTimes
{
    public static ActivityTimeSpan Of(Activity activity, bool withHealth = true)
    {
        if (withHealth && activity is { HealthStart: { } healthStart, HealthEnd: { } healthEnd })
        {
            return new ActivityTimeSpan(healthStart, healthEnd, ActivityTimeSource.Health);
        }

        if (activity is { TimeSource: not ActivityTimeSource.Events, TimedStart: { } start, TimedEnd: { } end })
        {
            return new ActivityTimeSpan(start, end, activity.TimeSource);
        }

        return new ActivityTimeSpan(activity.StartedAt, activity.LastEventAt, ActivityTimeSource.Events);
    }
}
