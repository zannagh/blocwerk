// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>One disputed grade, for the mark in the app's lists.</summary>
/// <param name="BoulderId">The boulder.</param>
/// <param name="Lap">The graded number of laps.</param>
/// <param name="Grade">The Font grade an ascent counts as now, or null while that is still the set grade.</param>
public sealed record DeviceGradeDispute(Guid BoulderId, int Lap, string? Grade);
