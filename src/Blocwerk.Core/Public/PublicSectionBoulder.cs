// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json.Serialization;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Gyms.Levels;

namespace Blocwerk.Core.Public;

/// <summary>
/// All a stranger is told of a boulder in a gym's section, as the site's owner decided. Nothing may be added here without a new
/// decision: the routes answer this record as it is.
/// </summary>
/// <param name="Id">The boulder.</param>
/// <param name="Name">Its name, or its colour's.</param>
/// <param name="Grade">Its grade as stored, or null.</param>
/// <param name="HoldColor">The key of its colour, or null.</param>
/// <param name="SetOn">The day it was set, or null.</param>
/// <param name="Rule">Its own rule, or null.</param>
/// <param name="Place">Its place as it was tapped, or null. The section may have been drawn anew since.</param>
/// <param name="Styles">The names of the styles the gym said it has. Never what climbers voted, and no numbers.</param>
/// <param name="HoldTypes">The names of the hold types the gym said it has, likewise.</param>
/// <param name="Level">Its level while the gym's own grades are on, for the pages, which show it instead of the grade. No route sends it.</param>
public sealed record PublicSectionBoulder(
    Guid Id, string Name, string? Grade, string? HoldColor, DateOnly? SetOn, string? Rule, SectionBoulderPlace? Place,
    IReadOnlyList<string> Styles, IReadOnlyList<string> HoldTypes, [property: JsonIgnore] BoulderLevel? Level = null);
