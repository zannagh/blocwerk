// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>
/// One activity as a phone matches workouts against it. <c>startedAt</c> and <c>lastEventAt</c> span the logged items;
/// <c>start</c> and <c>end</c> are the times that count, from <c>timeSource</c>. <c>sessionEnds</c> has one entry for each
/// session in the activity, by its start: <c>App</c>, <c>Web</c> (website or wall tablet) or <c>Unknown</c>.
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
    string? EffortSource,
    int AttemptCount,
    IReadOnlyList<string> SessionEnds);
