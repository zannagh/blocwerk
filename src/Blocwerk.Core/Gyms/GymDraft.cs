// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Gyms;

/// <summary>What a person enters to add or change a gym.</summary>
/// <param name="Name">The gym's name.</param>
/// <param name="Kind">Gym; Crag is refused for now.</param>
/// <param name="Address">Street and town.</param>
/// <param name="Latitude">Optional; only together with <paramref name="Longitude"/>.</param>
/// <param name="Longitude">Optional; only together with <paramref name="Latitude"/>.</param>
/// <param name="ExternalGymId">The same gym on TopLogger, when known.</param>
public sealed record GymDraft(string? Name, GymKind Kind, string? Address, double? Latitude, double? Longitude, Guid? ExternalGymId)
{
    /// <summary>Gets whether to add it although a gym of this name is listed in this town; null when not said (app admins then do).</summary>
    public bool? AddAnyway { get; init; }
}
