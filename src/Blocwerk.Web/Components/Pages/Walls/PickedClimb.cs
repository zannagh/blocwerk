// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;

namespace Blocwerk.Web.Components.Pages.Walls;

/// <summary>Logs a climb at the date and time picked on the boulder page's card.</summary>
public static class PickedClimb
{
    /// <summary>
    /// Stores the picked clock time as it is (offset zero) and says so, which keeps the picked day the same for every
    /// viewer. It is no real moment, so it starts no session.
    /// </summary>
    /// <param name="attempts">The attempt service.</param>
    /// <param name="boulderId">The boulder.</param>
    /// <param name="type">How it went.</param>
    /// <param name="picked">The clock time as picked.</param>
    /// <param name="laps">The finished laps on a circuit; null when not stated.</param>
    /// <returns>The stored attempt.</returns>
    public static Task<Attempt> LogAsync(IAttemptService attempts, Guid boulderId, AttemptType type, DateTime picked, int? laps = null) =>
        attempts.LogAttemptAsync(
            boulderId,
            type,
            timestamp: new DateTimeOffset(DateTime.SpecifyKind(picked, DateTimeKind.Unspecified), TimeSpan.Zero),
            startsSession: false,
            timeIsWallClock: true,
            laps: laps);
}
