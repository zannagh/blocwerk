// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Shared;

/// <summary>One column of the votes on a grade.</summary>
/// <param name="Label">The grade in the reader's scale.</param>
/// <param name="Count">How many say so, the setter's grade counted as one.</param>
/// <param name="IsSet">Whether it is the set grade.</param>
/// <param name="Score">The grade in points, which places the average between the columns.</param>
public sealed record GradeVoteColumn(string Label, int Count, bool IsSet, int Score = 0);
