// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services.Health;

/// <summary>
/// The caller's opt-in to keeping Apple Health data on this server, and what is kept then: a workout's start, end and
/// effort rating on one of their activities. Matching happens on the phone; the workouts themselves never arrive.
/// Every method refuses on a wall's tablet with an <see cref="InvalidOperationException"/>.
/// </summary>
public interface IHealthTimeService
{
    /// <summary>When the caller opted in, or null.</summary>
    Task<DateTimeOffset?> GetOptInAsync(CancellationToken ct = default);

    /// <summary>What the caller's profile says about it, or null when they have not opted in.</summary>
    Task<HealthUse?> GetUseAsync(CancellationToken ct = default);

    /// <summary>Opts in or out. Opting out deletes every stored Health time and Health rating of the caller.</summary>
    Task<DateTimeOffset?> SetOptInAsync(bool enabled, CancellationToken ct = default);

    /// <summary>
    /// Says that ratings from Health may count in the caller's effort statistics, or takes that back. Opting out takes it
    /// back too.
    /// </summary>
    /// <returns>False when the caller has not opted in, so there is nothing to allow.</returns>
    /// <exception cref="ApiKeySessionRestrictedException">A yes in a session signed in with an API key.</exception>
    Task<bool> SetRatingsCountAsync(bool enabled, CancellationToken ct = default);

    /// <summary>Stores a workout's times on one of the caller's activities. Sending the same again changes nothing.</summary>
    Task<HealthTimeOutcome> SetTimeAsync(Guid activityId, HealthTimeSubmission submission, CancellationToken ct = default);

    /// <summary>Removes an activity's Health times and Health rating (Undo); false when it is not the caller's.</summary>
    Task<bool> ClearTimeAsync(Guid activityId, CancellationToken ct = default);

    /// <summary>The caller's activities that started at or after <paramref name="since"/>, newest first.</summary>
    Task<HealthSyncPage> GetActivitiesAsync(DateTimeOffset since, CancellationToken ct = default);
}
