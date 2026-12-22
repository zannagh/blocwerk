// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Gyms;

/// <summary>What the "in a gym" setting of a wall shows somebody who may take the wall out.</summary>
/// <param name="GymId">The gym the wall is in.</param>
/// <param name="GymName">Its name.</param>
/// <param name="IsOwner">True for the wall's owner, who keeps the wall; false for an admin of the gym, who loses it.</param>
public sealed record GymWallState(Guid GymId, string GymName, bool IsOwner);
