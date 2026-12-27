// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services.Activities;

/// <summary>
/// Moves one of the caller's own climbs to another day or time. It leaves the session and activity it was in and joins the
/// one at its place that holds the new time, or the day's climbing there, or makes a new entry. An entry left empty is
/// removed, unless the climber put something into it by hand.
/// </summary>
public interface ILogMoveService
{
    /// <summary>Moves a tick on a wall's or a gym's boulder; null for one that is not the caller's.</summary>
    /// <param name="attemptId">The tick.</param>
    /// <param name="to">The new time.</param>
    /// <param name="ct">Cancels the move.</param>
    /// <returns>What moved, or null.</returns>
    Task<LogMoved?> MoveAttemptAsync(Guid attemptId, LogTime to, CancellationToken ct = default);

    /// <summary>Moves a climb logged by grade, in a gym or in none; null for one that is not the caller's.</summary>
    /// <param name="ascentId">The climb.</param>
    /// <param name="to">The new time.</param>
    /// <param name="ct">Cancels the move.</param>
    /// <returns>What moved, or null.</returns>
    Task<LogMoved?> MoveAscentAsync(Guid ascentId, LogTime to, CancellationToken ct = default);
}
