// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Gyms;

/// <summary>One open section of a gym, as anybody who opens the gym's page sees it.</summary>
/// <param name="Id">The section.</param>
/// <param name="Name">Its name.</param>
/// <param name="Boulders">How many boulders stand there now, as many as its page lists for this reader.</param>
/// <param name="LastSet">The latest day one of them was set, or null when no day is known.</param>
/// <param name="Colors">The hold colours of the boulders there, in the order of <see cref="SectionColors.Keys"/>.</param>
public sealed record GymSectionCard(Guid Id, string Name, int Boulders, DateOnly? LastSet, IReadOnlyList<string> Colors)
{
    // Counts and days only, nobody's name.
    internal static GymSectionCard Of(Guid id, string name, IReadOnlyList<(DateOnly? SetOn, string? HoldColor)> standing) => new(
        id,
        name,
        standing.Count,
        standing.Max(b => b.SetOn),
        SectionColors.Keys.Where(key => standing.Any(b => b.HoldColor == key)).ToList());
}
