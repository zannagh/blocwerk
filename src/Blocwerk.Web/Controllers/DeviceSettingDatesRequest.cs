// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>The dates the app sets.</summary>
/// <param name="SectionIds">The gym's open sections.</param>
/// <param name="Day">A day after today on the gym's clock.</param>
/// <param name="FinishBy">By when setting is finished that day; null for the gym's usual time.</param>
/// <param name="TimeZone">The gym's IANA time zone; needed for its first date, kept when null.</param>
public sealed record DeviceSettingDatesRequest(IReadOnlyList<Guid>? SectionIds, DateOnly? Day, TimeOnly? FinishBy, string? TimeZone);
