// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Grades;

namespace Blocwerk.Core.Attention;

/// <summary>A disputed grade's two answers, and what the reader saw when choosing.</summary>
/// <param name="Lap">The graded number of laps.</param>
/// <param name="SetGrade">The set grade, in Font.</param>
/// <param name="SetLabel">The set grade in the reader's scale.</param>
/// <param name="MoveTo">The grade most votes give, in Font.</param>
/// <param name="MoveLabel">The same in the reader's scale.</param>
/// <param name="Seen">What a decision is checked against, so two people deciding at once do not both win.</param>
public sealed record AttentionGradeQuestion(int Lap, string SetGrade, string SetLabel, string MoveTo, string MoveLabel, GradeSeen Seen);
