// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Gyms.Plan;

/// <summary>A date that may be due, as one look found it.</summary>
/// <param name="SectionId">The section.</param>
/// <param name="GymId">Its gym.</param>
/// <param name="Day">The day.</param>
/// <param name="TimeZoneId">The gym's time zone.</param>
/// <param name="Told">Whether the admins were told.</param>
internal sealed record SettingPlanDue(Guid SectionId, Guid GymId, DateOnly Day, string? TimeZoneId, bool Told);
