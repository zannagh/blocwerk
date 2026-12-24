// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Services.Health;

namespace Blocwerk.Web.Controllers;

/// <summary>Projects the Health sync page onto its wire shape.</summary>
internal static class HealthMappings
{
    public static HealthSyncResponse ToResponse(this HealthSyncPage page) =>
        new(page.Activities.Select(ToResponse).ToList(), page.Complete);

    private static HealthSyncActivityResponse ToResponse(HealthSyncActivity item)
    {
        var activity = item.Activity;
        var times = ActivityTimes.Of(activity);
        return new HealthSyncActivityResponse(
            activity.Id,
            activity.Revision,
            activity.StartedAt,
            activity.LastEventAt,
            times.Start,
            times.End,
            times.Source.ToString(),
            item.DurationMinutes,
            activity.DurationMinutes.HasValue,
            activity.ExternalGymId is not null,
            item.BoulderCount,
            item.HangboardCount,
            item.PullupCount,
            activity.Effort,
            Activity.ShownEffortSource(activity.Effort, activity.EffortSource)?.ToString(),
            item.AttemptCount,
            item.SessionEnds.Select(e => e?.ToString() ?? "Unknown").ToList());
    }
}
