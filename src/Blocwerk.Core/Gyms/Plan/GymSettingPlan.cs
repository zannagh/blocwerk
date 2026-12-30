// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Gyms.Plan;

/// <summary>A gym's setting plan as a signed-in reader of the gym sees it.</summary>
/// <param name="TimeZoneId">The gym's time zone; null while no date was ever set.</param>
/// <param name="UsualFinishBy">By when setting is usually finished.</param>
/// <param name="Runs">Whether the reader runs the gym, and may change the plan.</param>
/// <param name="Today">The day on the gym's clock.</param>
/// <param name="Sections">The open sections by name.</param>
public sealed record GymSettingPlan(
    string? TimeZoneId, TimeOnly UsualFinishBy, bool Runs, DateOnly Today, IReadOnlyList<SectionPlanView> Sections);
