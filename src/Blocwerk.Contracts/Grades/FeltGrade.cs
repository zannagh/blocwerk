// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Helpers;

/// <summary>One vote on a grade as it counts.</summary>
/// <param name="Grade">The grade it is for, in either scale.</param>
/// <param name="Reach">
/// For a vote given in a gym's level: what the level next to the boulder's counts as, on the vote's side. The vote may count
/// that far even where it is more than <see cref="DisputedGrade.FurthestVote"/> grades. Null for a vote by grade.
/// </param>
public sealed record FeltGrade(string Grade, string? Reach = null);
