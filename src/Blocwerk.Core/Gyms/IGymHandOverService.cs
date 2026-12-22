// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Gyms;

/// <summary>
/// Handing a gym to its official owner. App admins only: every method refuses anybody else with
/// <see cref="UnauthorizedAccessException"/>, and a kiosk tablet.
/// </summary>
public interface IGymHandOverService
{
    /// <summary>The gyms whose name contains <paramref name="name"/> (at least two characters), hidden ones too.</summary>
    Task<IReadOnlyList<GymHandOverGym>> GymsAsync(string? name, CancellationToken ct = default);

    /// <summary>
    /// The accounts with exactly this confirmed e-mail address or login name. Nothing else is searched, so a gym is never
    /// handed to somebody who only has a similar name.
    /// </summary>
    Task<IReadOnlyList<GymHandOverPerson>> PeopleAsync(string? account, CancellationToken ct = default);

    /// <summary>Makes the person the gym's maintainer (<see cref="IGymService.HandOverAsync"/>) and tells them.</summary>
    Task HandOverAsync(Guid gymId, Guid userId, CancellationToken ct = default);

    /// <summary>Hides or shows the gym (<see cref="IGymService.SetHiddenAsync"/>).</summary>
    Task SetHiddenAsync(Guid gymId, bool hidden, CancellationToken ct = default);
}
