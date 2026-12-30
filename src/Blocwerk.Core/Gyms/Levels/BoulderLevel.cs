// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json.Serialization;
using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Gyms.Levels;

/// <summary>A boulder's level as its readers are shown it; there is none while the gym's own grades are off.</summary>
/// <param name="Id">The level.</param>
/// <param name="Name">What the gym calls it.</param>
/// <param name="From">The easiest grade of its range, whole Font.</param>
/// <param name="To">The hardest; null for a top level that is open.</param>
/// <param name="IsExact">Whether the boulder's grade is its own, else only the level's rough one.</param>
public sealed record BoulderLevel(
    Guid Id, string Name, string From, string? To, [property: JsonPropertyName("exact")] bool IsExact)
{
    /// <summary>Gets a value indicating whether the gym no longer offers it: a level offered now can have the same name.</summary>
    [JsonIgnore]
    public bool IsRetired { get; init; }

    /// <summary>The level of one boulder.</summary>
    /// <param name="levels">The gym's levels, or null while they are off.</param>
    /// <param name="id">The boulder's level, or null.</param>
    /// <param name="isExact">Whether the boulder's grade is its own.</param>
    internal static BoulderLevel? Of(IReadOnlyList<GymGradeLevel>? levels, Guid? id, bool isExact) =>
        levels?.FirstOrDefault(l => l.Id == id) is { } level
            ? new BoulderLevel(level.Id, level.Name, level.From, level.To, isExact) { IsRetired = level.IsRetired }
            : null;
}
