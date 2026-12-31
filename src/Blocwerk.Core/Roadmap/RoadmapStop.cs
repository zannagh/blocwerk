// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Roadmap;

/// <summary>One release in a lane of the roadmap.</summary>
/// <param name="Id">What the address names it by.</param>
/// <param name="Name">The short name in the strip.</param>
/// <param name="FullName">The name over its items.</param>
/// <param name="Kind">Out now, coming, or not part of a release yet.</param>
/// <param name="About">The milestone's description, or null.</param>
/// <param name="Day">The planned day, or the day it came out; null without one.</param>
/// <param name="Items">What is in it, most finished first. Empty for what is out.</param>
/// <param name="Notes">What an out release brought, as plain lines.</param>
public sealed record RoadmapStop(
    string Id,
    string Name,
    string FullName,
    RoadmapStopKind Kind,
    string? About,
    DateOnly? Day,
    IReadOnlyList<RoadmapItem> Items,
    IReadOnlyList<string> Notes)
{
    /// <summary>Gets whether it is being discussed only: it has items, and none has its first step.</summary>
    public bool Talk => Kind != RoadmapStopKind.Out && Items.Count > 0 && Items.All(i => i.Talk);

    /// <summary>Gets whether something in it got past the first step.</summary>
    public bool Busy => Kind != RoadmapStopKind.Out && Items.Any(i => i.Done > 1);

    /// <summary>Gets how many items are past "checked".</summary>
    public int Ready => Items.Count(i => i.Done > 3);
}
