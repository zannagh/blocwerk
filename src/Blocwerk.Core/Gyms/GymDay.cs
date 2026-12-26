// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Gyms;

/// <summary>What hung in a gym on one day, for somebody who adds what they climbed then.</summary>
/// <param name="Day">The day.</param>
/// <param name="Sections">The open sections that had a boulder that day, by name.</param>
public sealed record GymDay(DateOnly Day, IReadOnlyList<GymDaySection> Sections);
