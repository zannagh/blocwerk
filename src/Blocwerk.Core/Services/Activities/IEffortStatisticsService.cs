// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services.Activities;

/// <summary>
/// Effort statistics, for the climber alone: it takes no user, and must never become part of
/// <see cref="UserProgression"/>, which other members' profiles share.
/// </summary>
public interface IEffortStatisticsService
{
    /// <summary>
    /// The caller's statistics. Ratings from Apple Health count only after their yes
    /// (<see cref="Entities.User.HealthRatingsCountSince"/>).
    /// </summary>
    /// <param name="ct">Cancels the read.</param>
    /// <returns>The statistics.</returns>
    /// <exception cref="InvalidOperationException">On a wall's tablet, where others look too.</exception>
    Task<EffortStatistics> GetAsync(CancellationToken ct = default);
}
