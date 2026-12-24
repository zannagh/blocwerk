// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Grades;

/// <summary>One disputed grade: somebody disagrees and nobody has decided.</summary>
/// <param name="BoulderId">The boulder.</param>
/// <param name="Lap">The graded number of laps.</param>
/// <param name="SetGrade">The set grade.</param>
/// <param name="CountsAs">The Font grade an ascent counts as now, or null while that is still the set grade.</param>
public sealed record GradeDispute(Guid BoulderId, int Lap, string SetGrade, string? CountsAs);
