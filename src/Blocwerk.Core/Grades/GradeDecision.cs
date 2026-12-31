// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Grades;

/// <summary>A setter's decision on a disputed grade, with what they saw when they took it.</summary>
/// <param name="MoveTo">The new grade, or null to keep the set one.</param>
/// <param name="Lap">The graded number of laps.</param>
/// <param name="Seen">What the screen showed; null for callers that do not say.</param>
public sealed record GradeDecision(string? MoveTo, int Lap = 1, GradeSeen? Seen = null)
{
    /// <summary>
    /// Gets a value indicating whether to refuse once no open vote disagrees: for a list that may be older than somebody
    /// else's decision, which keeping the grade would leave looking unchanged.
    /// </summary>
    public bool OnlyWhileDisputed { get; init; }
}
