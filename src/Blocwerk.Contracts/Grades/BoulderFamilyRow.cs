// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Helpers;

/// <summary>One row of a boulder list: a boulder and the published variants it stands for.</summary>
/// <param name="VariantCount">How many published variants the row stands for.</param>
/// <param name="GradeRange">The family's grade, lowest to highest; one grade when all are equal; null when none is set.</param>
/// <param name="LowestScore">The score of the family's lowest grade for one lap; 0 when none is graded. The list sorts by it.</param>
/// <param name="Grades">The grade of every published member, the row's own included, with a circuit's lap grades.</param>
/// <param name="VariantNames">The names of the variants, which the list's search also finds the row by.</param>
/// <param name="VariantIds">The variants the row stands for, so a filter can match the family through any of them.</param>
/// <param name="Styles">Every style tag a published member carries: the family shows under each of them.</param>
/// <param name="HoldTypes">Every effective hold type a published member has: the family shows under each of them.</param>
/// <param name="Circuit">The row's tag when a member is climbed in laps: "circuit", the one variant that is, or how many are; null otherwise.</param>
/// <param name="CircuitVariants">The names of the variants that are climbed in laps.</param>
public sealed record BoulderFamilyRow(
    int VariantCount,
    string? GradeRange,
    int LowestScore,
    IReadOnlyList<string?> Grades,
    IReadOnlyList<string> VariantNames,
    BoulderStyle Styles = BoulderStyle.None,
    IReadOnlyList<Guid>? VariantIds = null,
    BoulderHoldType HoldTypes = BoulderHoldType.None,
    string? Circuit = null,
    IReadOnlyList<string>? CircuitVariants = null);
