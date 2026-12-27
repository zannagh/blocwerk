// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Gyms;

/// <summary>
/// A person's own settings per gym: the gyms they starred and the filter they left on a gym's map. Every call reads and
/// changes the caller's own rows only; nobody else sees them. Never from a kiosk tablet.
/// </summary>
public interface IGymPreferenceService
{
    /// <summary>Gets the gyms the caller starred, oldest star first.</summary>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The gym ids.</returns>
    Task<IReadOnlyList<Guid>> FavouriteIdsAsync(CancellationToken ct = default);

    /// <summary>
    /// Stars a gym or takes the star back; saying what already is changes nothing. A gym the caller may not read (hidden, or
    /// not there) is refused with "Gym not found"; taking a star back is always possible.
    /// </summary>
    /// <param name="gymId">The gym.</param>
    /// <param name="on">True to star it.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>A task that completes when it is saved.</returns>
    Task SetFavouriteAsync(Guid gymId, bool on, CancellationToken ct = default);

    /// <summary>Gets what the caller left filtered on a gym's map.</summary>
    /// <param name="gymId">The gym.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The filter, or null when none is kept.</returns>
    Task<GymFilterMemory?> FilterAsync(Guid gymId, CancellationToken ct = default);

    /// <summary>
    /// Keeps the caller's filter on a gym's map, replacing the one before; null or an empty one takes it away. Colours not
    /// in <see cref="SectionColors.Keys"/> are dropped, and a colour named twice is kept once. A gym the caller may not
    /// read is refused with "Gym not found", but taking the filter away is always possible.
    /// </summary>
    /// <param name="gymId">The gym.</param>
    /// <param name="filter">The filter, or null.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>A task that completes when it is saved.</returns>
    Task SaveFilterAsync(Guid gymId, GymFilterMemory? filter, CancellationToken ct = default);
}
