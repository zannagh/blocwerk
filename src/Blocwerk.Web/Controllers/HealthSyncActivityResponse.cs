// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>
/// One activity as a phone matches workouts against it. <c>startedAt</c> and <c>lastEventAt</c> span the logged items;
/// <c>start</c> and <c>end</c> are the times that count, from <c>timeSource</c>.
/// </summary>
public sealed record HealthSyncActivityResponse(
    Guid Id,
    int Revision,
    DateTimeOffset StartedAt,
    DateTimeOffset LastEventAt,
    DateTimeOffset Start,
    DateTimeOffset End,
    string TimeSource,
    int DurationMinutes,
    bool DurationIsManual,
    bool GymImport,
    int BoulderCount,
    int HangboardCount,
    int PullupCount,
    int? Effort,
    string? EffortSource);
