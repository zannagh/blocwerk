// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Gyms;

/// <summary>What climbers say a gym's boulder is like, and what of it the gym shows. Never from a kiosk tablet.</summary>
public interface ISectionStyleService
{
    /// <summary>
    /// Sets the caller's whole choice on a boulder that stands there, so sending less takes back. For whoever may take part
    /// there and has a log of the boulder or added it; at most <see cref="SectionStyleChoice.Most"/>. Taking all of it back
    /// is always possible, also for somebody barred or in a closed section.
    /// </summary>
    /// <param name="boulderId">The boulder.</param>
    /// <param name="styles">The built-in styles.</param>
    /// <param name="holdTypes">The built-in hold types.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>A task that completes when it is saved.</returns>
    Task VoteAsync(Guid boulderId, BoulderStyle styles, BoulderHoldType holdTypes, CancellationToken ct = default);

    /// <summary>Sets which voted styles and hold types are not shown on a boulder. For the people who run the gym.</summary>
    /// <param name="boulderId">The boulder.</param>
    /// <param name="styles">All the hidden styles from now on.</param>
    /// <param name="holdTypes">All the hidden hold types from now on.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>A task that completes when it is saved.</returns>
    Task HideAsync(Guid boulderId, BoulderStyle styles, BoulderHoldType holdTypes, CancellationToken ct = default);
}
