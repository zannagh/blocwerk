// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Gyms;

/// <summary>One boulder standing in an open section, as the gym's map shows and filters it. It names nobody.</summary>
/// <param name="Id">The boulder.</param>
/// <param name="SectionId">Its section.</param>
/// <param name="Name">Its name, or its colour's.</param>
/// <param name="Grade">Its grade, or null.</param>
/// <param name="HoldColor">The key of its colour, or null.</param>
/// <param name="SetOn">The day it was set, or null.</param>
/// <param name="Place">Its place as it was tapped, or null. The section may have been drawn anew since: only one inside it counts.</param>
/// <param name="Tags">Its styles and hold types.</param>
public sealed record GymMapBoulder(
    Guid Id, Guid SectionId, string Name, string? Grade, string? HoldColor, DateOnly? SetOn, SectionBoulderPlace? Place, SectionBoulderTags? Tags = null);
