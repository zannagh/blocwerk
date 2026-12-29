// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json.Serialization;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms.Levels;

namespace Blocwerk.Core.Gyms;

/// <summary>One boulder standing in an open section, as the gym's map shows and filters it. It names nobody.</summary>
/// <param name="Id">The boulder.</param>
/// <param name="SectionId">Its section.</param>
/// <param name="Name">Its name, or its colour's.</param>
/// <param name="Grade">Its grade, or null.</param>
/// <param name="HoldColor">The key of its colour, or null.</param>
/// <param name="SetOn">The day it was set, or null.</param>
/// <param name="Place">Its place as it was tapped, or null. The section may have been drawn anew since: only one inside it counts.</param>
/// <param name="Best">The reader's own best result on it, or null when they have not logged it.</param>
/// <param name="Tags">Its styles and hold types.</param>
/// <param name="Level">Its level while the gym's own grades are on, else null.</param>
public sealed record GymMapBoulder(
    Guid Id, Guid SectionId, string Name, string? Grade, string? HoldColor, DateOnly? SetOn, SectionBoulderPlace? Place,
    [property: JsonIgnore] AttemptType? Best = null, SectionBoulderTags? Tags = null,
    [property: JsonIgnore] BoulderLevel? Level = null)
{
    /// <summary>The caller's own best result on it, Attempt, Send or Flash; null when they have not logged it.</summary>
    public string? MyBest => Best?.ToString();
}
