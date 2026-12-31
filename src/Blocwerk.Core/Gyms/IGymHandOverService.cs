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

    /// <summary>
    /// What was done in the gym, by whom and to whom, the latest first and at most <see cref="GymHandOverService.LogLimit"/>.
    /// Boulders marked as gone are left out: there can be many a day, and they say nothing about who runs the gym.
    /// </summary>
    Task<IReadOnlyList<GymLogView>> LogAsync(Guid gymId, CancellationToken ct = default);

    /// <summary>
    /// Makes the person the gym's maintainer (<see cref="IGymService.HandOverAsync"/>) and tells them, and with
    /// <paramref name="alone"/> also everybody who loses their role by it.
    /// </summary>
    /// <remarks>Admins who are demoted by <paramref name="demoteOthers"/> are told too. <paramref name="tellNewMaintainer"/> false leaves the new maintainer's notice to the caller.</remarks>
    /// <returns>How many lost their role.</returns>
    Task<int> HandOverAsync(Guid gymId, Guid userId, bool alone = false, CancellationToken ct = default, bool demoteOthers = false, bool tellNewMaintainer = true);

    /// <summary>What deleting the gym would touch (<see cref="IGymService.PreviewDeleteAsync"/>).</summary>
    Task<GymRemovalPreview> PreviewDeleteAsync(Guid gymId, CancellationToken ct = default);

    /// <summary>Deletes a hidden gym for good (<see cref="IGymService.DeleteAsync"/>).</summary>
    Task DeleteAsync(Guid gymId, string typedName, bool removeNames, CancellationToken ct = default);

    /// <summary>Hides or shows the gym (<see cref="IGymService.SetHiddenAsync"/>).</summary>
    Task SetHiddenAsync(Guid gymId, bool hidden, CancellationToken ct = default);
}
