// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Web.Controllers;

/// <summary>One of the caller's own logs of a boulder in a gym's section.</summary>
/// <param name="Id">The log, deleted with <c>DELETE /api/v1/me/attempts/{id}</c>.</param>
/// <param name="Type">Attempt, Send or Flash.</param>
/// <param name="Timestamp">When it was.</param>
/// <param name="TimeIsWallClock">Whether the time was picked by hand: show it as it is, not moved into the phone's time zone.</param>
/// <param name="Laps">The laps of a send or flash on a circuit, or null.</param>
public sealed record DeviceSectionLog(Guid Id, string Type, DateTimeOffset Timestamp, bool TimeIsWallClock, int? Laps)
{
    /// <summary>The app's shape of <paramref name="attempt"/>.</summary>
    public static DeviceSectionLog From(Attempt attempt) =>
        new(attempt.Id, attempt.Type.ToString(), attempt.Timestamp, attempt.TimeIsWallClock == true, attempt.Laps);
}
