// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Web.State;

namespace Blocwerk.Web.Controllers;

/// <summary>A re-detect plan as the app polls it.</summary>
/// <param name="PlanId">The plan.</param>
/// <param name="State">Running, Ready or Failed.</param>
/// <param name="ExpiresAt">When the plan is forgotten (from when it is ready).</param>
/// <param name="Plan">Once Ready: the proposals, the detections and the summary.</param>
/// <param name="Message">Once Failed: why.</param>
public sealed record DeviceRedetectStateResponse(
    Guid PlanId, string State, DateTimeOffset ExpiresAt, DeviceRedetectPlanResponse? Plan, string? Message)
{
    /// <summary>The state of <paramref name="entry"/>.</summary>
    public static DeviceRedetectStateResponse From(Guid planId, RedetectPlanEntry entry) =>
        new(
            planId,
            entry.State,
            entry.ExpiresAt,
            entry.Plan is { } plan ? DeviceRedetectPlanResponse.From(plan) : null,
            entry.Failure);
}
