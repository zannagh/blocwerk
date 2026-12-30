// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Gyms;

/// <summary>What a person left filtered on a gym's map.</summary>
/// <param name="Colors">The colour keys (<see cref="SectionColors.Keys"/>); empty for none.</param>
/// <param name="From">The easiest grade, or one of the gym's levels as <see cref="LevelMark"/> and its id, or null.</param>
/// <param name="To">The hardest one, or null.</param>
/// <param name="Like">The style slug the boulders are like, or null.</param>
public sealed record GymFilterMemory(IReadOnlyList<string> Colors, string? From, string? To, string? Like)
{
    /// <summary>What stands before a level's id, which no grade starts with.</summary>
    public const string LevelMark = "level:";

    /// <summary>Gets a value indicating whether nothing is filtered.</summary>
    public bool IsEmpty => Colors.Count == 0 && From is null && To is null && Like is null;

    /// <summary>Gets a value indicating whether the range is of the gym's levels.</summary>
    public bool HasLevels => IsLevel(From) || IsLevel(To);

    /// <summary>Whether an end of the range is a level.</summary>
    public static bool IsLevel(string? end) => end?.StartsWith(LevelMark, StringComparison.Ordinal) == true;

    /// <summary>The filter for a reader who knows no levels: without them.</summary>
    public GymFilterMemory WithoutLevels() => this with { From = IsLevel(From) ? null : From, To = IsLevel(To) ? null : To };
}
