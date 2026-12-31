// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Gyms;

/// <summary>A gym as a signed-in person reads it.</summary>
/// <param name="Id">The gym.</param>
/// <param name="Name">Its name.</param>
/// <param name="Kind">Gym or crag.</param>
/// <param name="Address">Street and town.</param>
/// <param name="Latitude">The latitude, when set.</param>
/// <param name="Longitude">The longitude, when set.</param>
/// <param name="ExternalGymId">The same gym on TopLogger, when linked.</param>
/// <param name="IsHidden">True while an app admin has it hidden; only its maintainers and app admins read it then.</param>
/// <param name="IsOwner">True when the reader maintains it.</param>
/// <param name="MyRole">The reader's role in it, or null.</param>
/// <param name="SyncedFromTopLogger">
/// True when the gym is linked to a TopLogger gym the reader has imported climbs from: what they also log here by grade
/// counts twice, and nothing removes the double.
/// </param>
/// <param name="ClimbersAddBoulders">True when the gym lets climbers add boulders to its sections and mark any there as gone.</param>
public sealed record GymView(
    Guid Id, string Name, GymKind Kind, string Address, double? Latitude, double? Longitude, Guid? ExternalGymId, bool IsHidden, bool IsOwner, GymRole? MyRole,
    bool SyncedFromTopLogger = false, bool ClimbersAddBoulders = false, bool OnlyOwnRunners = false);
