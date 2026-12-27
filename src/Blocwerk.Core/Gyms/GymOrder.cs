// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Gyms;

/// <summary>How a person's list of gyms is ordered: their home gym, then the ones they starred, then the rest.</summary>
public static class GymOrder
{
    /// <summary>
    /// Puts the home gym first, then the starred gyms by name, then the others by name; names compare by ordinal letters,
    /// ignoring case. Gyms of the same name keep the order they came in.
    /// </summary>
    /// <param name="gyms">The gyms.</param>
    /// <param name="favourites">The ids of the starred gyms.</param>
    /// <param name="home">The home gym, or null.</param>
    /// <returns>The same gyms, ordered.</returns>
    public static IReadOnlyList<GymView> Sort(IEnumerable<GymView> gyms, IReadOnlySet<Guid> favourites, Guid? home) =>
        gyms.OrderBy(g => g.Id == home ? 0 : favourites.Contains(g.Id) ? 1 : 2)
            .ThenBy(g => g.Name, StringComparer.OrdinalIgnoreCase)
            .ToList();
}
