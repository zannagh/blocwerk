// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;
using Blocwerk.Core.Gyms.Levels;

namespace Blocwerk.Core.Public;

/// <summary>
/// A boulder as a stranger sees it on a gym's map: the fields the section page shows already, and nothing more. Nothing may be
/// added here without a new decision.
/// </summary>
/// <param name="Id">The boulder.</param>
/// <param name="SectionId">Its section.</param>
/// <param name="Name">Its name, or its colour's.</param>
/// <param name="Grade">Its grade as stored, or null.</param>
/// <param name="HoldColor">The key of its colour, or null.</param>
/// <param name="SetOn">The day it was set, or null.</param>
/// <param name="Place">Its place as it was tapped. The section may have been drawn anew since.</param>
/// <param name="Level">Its level while the gym's own grades are on, which is shown instead of the grade.</param>
public sealed record PublicMapBoulder(Guid Id, Guid SectionId, string Name, string? Grade, string? HoldColor, DateOnly? SetOn, SectionBoulderPlace Place,
    BoulderLevel? Level = null)
{
    /// <summary>The same as a section's list has it, for the drawing of the map.</summary>
    public PublicSectionBoulder AsSectionBoulder() => new(Id, Name, Grade, HoldColor, SetOn, null, Place, [], [], Level);
}
