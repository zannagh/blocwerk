// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Grades;

/// <summary>What a disputed grade counts as, for the vote bars and the mark.</summary>
/// <param name="Label">The grade it counts as, in the reader's scale; the set one's while it is still that.</param>
/// <param name="Score">The average in points, which places it between the columns.</param>
/// <param name="CountsAs">The Font grade it counts as, or null while that is still the set grade.</param>
public sealed record GradeAverage(string Label, int Score, string? CountsAs);
