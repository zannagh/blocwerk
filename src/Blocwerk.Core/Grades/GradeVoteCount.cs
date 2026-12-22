// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Grades;

/// <summary>How many people gave a boulder a grade.</summary>
/// <param name="Grade">The Font grade.</param>
/// <param name="Label">The grade in the reader's scale.</param>
/// <param name="Count">The votes, the setters' own not included.</param>
public sealed record GradeVoteCount(string Grade, string Label, int Count);
