// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Gyms;

/// <summary>What a person left filtered on a gym's map.</summary>
/// <param name="Colors">The colour keys (<see cref="SectionColors.Keys"/>); empty for none.</param>
/// <param name="From">The easiest grade, or null.</param>
/// <param name="To">The hardest grade, or null.</param>
/// <param name="Like">The style slug the boulders are like, or null.</param>
public sealed record GymFilterMemory(IReadOnlyList<string> Colors, string? From, string? To, string? Like)
{
    /// <summary>Gets a value indicating whether nothing is filtered.</summary>
    public bool IsEmpty => Colors.Count == 0 && From is null && To is null && Like is null;
}
