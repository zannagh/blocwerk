// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Gyms;

/// <summary>What deleting a gym touches, read before the admin confirms.</summary>
/// <param name="Name">The gym's name, which is typed to confirm.</param>
/// <param name="Sections">Its sections, closed ones too.</param>
/// <param name="Boulders">The boulders in them.</param>
/// <param name="LoggedBoulders">Those somebody logged a climb on: their name and grade stay for those logs.</param>
/// <param name="Climbers">The people who logged a climb or a session in the gym.</param>
/// <param name="Walls">The walls with photos that leave it and stay their owners'.</param>
public sealed record GymRemovalPreview(string Name, int Sections, int Boulders, int LoggedBoulders, int Climbers, int Walls);
