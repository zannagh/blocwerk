// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Gyms;

/// <summary>What handing a gym over changed.</summary>
/// <param name="NewMaintainer">Whether the gym has another maintainer now; false when they ran it already.</param>
/// <param name="LostRole">Who lost their role with it.</param>
/// <param name="Demoted">Who stayed, but as moderators instead of admins.</param>
public sealed record GymHandOverOutcome(bool NewMaintainer, IReadOnlyList<Guid> LostRole, IReadOnlyList<Guid>? Demoted = null);
