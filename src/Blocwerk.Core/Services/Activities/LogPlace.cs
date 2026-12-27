// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services.Activities;

/// <summary>Where a climb was: a home wall, a gym (its sections or by grade), or no place.</summary>
/// <param name="WallId">The home wall; null in a gym and for no place.</param>
/// <param name="GymId">The gym; null on a home wall and for no place.</param>
/// <param name="Name">The wall's or the gym's name, for the answer.</param>
internal sealed record LogPlace(Guid? WallId, Guid? GymId, string? Name);
