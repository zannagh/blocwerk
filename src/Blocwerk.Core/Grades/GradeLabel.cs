// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Grades;

/// <summary>A grade and how the reader's scale writes it.</summary>
/// <param name="Grade">The Font grade.</param>
/// <param name="Label">The grade in the reader's scale.</param>
public sealed record GradeLabel(string Grade, string Label);
