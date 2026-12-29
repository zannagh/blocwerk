// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Gyms;

/// <summary>What somebody enters about a boulder in a section.</summary>
/// <param name="Grade">
/// A grade of either scale. Null leaves the grade of a boulder that is changed, so a form sends one only when it was picked.
/// Beside <paramref name="LevelId"/> it is the boulder's own grade; without it, the level's rough one counts.
/// </param>
/// <param name="HoldColor">One of <see cref="SectionColors.Keys"/>.</param>
/// <param name="Name">A name, or null: it is then called by its colour.</param>
/// <param name="SetOn">The day it was set, if known.</param>
/// <param name="Rule">A rule of its own ("no arete"), or null.</param>
/// <param name="Place">Its place on the gym's map. Null leaves it: a client that does not know places takes none away.</param>
/// <param name="Styles">The gym's word on its styles, only from the people who run it. Null leaves them.</param>
/// <param name="HoldTypes">The gym's word on its hold types, likewise.</param>
/// <param name="LevelId">The level picked, in a gym with grades of its own. Null leaves it, or lets the grade find one.</param>
public sealed record SectionBoulderInput(
    string? Grade, string HoldColor, string? Name = null, DateOnly? SetOn = null, string? Rule = null, SectionBoulderPlaceChange? Place = null,
    BoulderStyle? Styles = null, BoulderHoldType? HoldTypes = null, Guid? LevelId = null);
