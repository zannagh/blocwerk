// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Services.Sessions;

/// <summary>A climb of a past session: a tick on a boulder or a climb by grade, tracked, with the instant it stands for.</summary>
/// <param name="Attempt">The tick, or null.</param>
/// <param name="Ascent">The climb by grade, or null.</param>
/// <param name="At">When it was.</param>
internal sealed record SessionClimb(Attempt? Attempt, GymAscent? Ascent, DateTimeOffset At)
{
    /// <summary>Puts the climb at <paramref name="at"/>, as an instant.</summary>
    /// <param name="at">The new instant.</param>
    public void MoveTo(DateTimeOffset at)
    {
        if (Attempt is not null)
        {
            (Attempt.Timestamp, Attempt.TimeIsWallClock) = (at, false);
        }

        if (Ascent is not null)
        {
            Ascent.LoggedAt = at;
        }
    }
}
