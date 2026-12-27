// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms.Map;
using Blocwerk.Core.Public;
using Blocwerk.Web.Controllers;

namespace Blocwerk.Web.Endpoints;

/// <summary>
/// One gym for somebody without an account: the sections as the app's route lists them, the published map and the dots on it
/// (every standing boulder of an open section with a place; empty without a map).
/// </summary>
public sealed record VisitorGymResponse(
    Guid Id, string Name, string Address, IReadOnlyList<DeviceGymSection> Sections, GymMapDocument? Map, IReadOnlyList<PublicMapBoulder> MapBoulders)
{
    /// <summary>The route's shape of <paramref name="gym"/>.</summary>
    public static VisitorGymResponse Of(PublicGymDetail gym, IReadOnlyList<PublicMapBoulder> mapBoulders) =>
        new(gym.Gym.Id, gym.Gym.Name, gym.Gym.Address, gym.Sections.Select(DeviceGymSection.From).ToList(), gym.Map, mapBoulders);
}
