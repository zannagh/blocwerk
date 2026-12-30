// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;

namespace Blocwerk.Web.Controllers;

/// <summary>A gym as the companion app reads it.</summary>
/// <param name="Id">The gym.</param>
/// <param name="Name">Its name.</param>
/// <param name="Kind">Gym or Crag.</param>
/// <param name="Address">Street and town.</param>
/// <param name="Latitude">The latitude, when set.</param>
/// <param name="Longitude">The longitude, when set.</param>
/// <param name="ExternalGymId">The same gym on TopLogger, when linked.</param>
/// <param name="IsHidden">True while an app admin has it hidden.</param>
/// <param name="IsOwner">True when the caller maintains it.</param>
/// <param name="MyRole">Admin, Moderator or null.</param>
/// <param name="IsFavourite">True when the caller starred this gym; false from a server that does not know stars.</param>
/// <param name="SyncedFromTopLogger">True when the caller has climbs from this gym that were imported from TopLogger: one logged here again by grade may count twice.</param>
/// <param name="ClimbersAddBoulders">True when the gym lets climbers add boulders to its sections and mark any there as gone.</param>
public sealed record DeviceGym(
    Guid Id, string Name, string Kind, string Address, double? Latitude, double? Longitude, Guid? ExternalGymId, bool IsHidden, bool IsOwner, string? MyRole,
    bool SyncedFromTopLogger = false, bool IsFavourite = false, bool ClimbersAddBoulders = false)
{
    /// <summary>The app's shape of <paramref name="gym"/>.</summary>
    public static DeviceGym From(GymView gym) => From(gym, null);

    /// <summary>The app's shape of <paramref name="gym"/>, starred when <paramref name="favourites"/> holds it.</summary>
    public static DeviceGym From(GymView gym, IReadOnlySet<Guid>? favourites) => new(
        gym.Id, gym.Name, gym.Kind.ToString(), gym.Address, gym.Latitude, gym.Longitude, gym.ExternalGymId, gym.IsHidden, gym.IsOwner, gym.MyRole?.ToString(), gym.SyncedFromTopLogger,
        favourites?.Contains(gym.Id) == true, gym.ClimbersAddBoulders);
}
