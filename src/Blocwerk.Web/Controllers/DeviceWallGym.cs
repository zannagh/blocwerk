// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;

namespace Blocwerk.Web.Controllers;

/// <summary>The gym a wall is in, for whoever may take the wall out of it.</summary>
/// <param name="GymId">The gym.</param>
/// <param name="GymName">Its name.</param>
/// <param name="IsOwner">True for the wall's owner, who keeps the wall; false for an admin of the gym, who loses it.</param>
public sealed record DeviceWallGym(Guid GymId, string GymName, bool IsOwner)
{
    /// <summary>The app's shape of <paramref name="state"/>.</summary>
    public static DeviceWallGym From(GymWallState state) => new(state.GymId, state.GymName, state.IsOwner);
}
