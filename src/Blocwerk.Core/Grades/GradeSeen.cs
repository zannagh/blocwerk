// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Grades;

/// <summary>What a screen showed when somebody pressed a button on it; a change since then refuses the press.</summary>
/// <param name="SetGrade">The set grade, or null when the boulder had none.</param>
/// <param name="Votes">The votes per Font grade; null for a vote, which only depends on the set grade.</param>
public sealed record GradeSeen(string? SetGrade, IReadOnlyDictionary<string, int>? Votes = null);
