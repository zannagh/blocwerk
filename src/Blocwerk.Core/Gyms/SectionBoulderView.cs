// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms.Levels;

namespace Blocwerk.Core.Gyms;

/// <summary>A boulder as a section's list shows it. Its name and rule are shown as written, as on a public wall.</summary>
/// <param name="Id">The boulder.</param>
/// <param name="Name">Its name, or its colour's.</param>
/// <param name="Grade">Its grade, or null.</param>
/// <param name="HoldColor">The key of its colour, or null.</param>
/// <param name="SetOn">The day it was set, or null.</param>
/// <param name="Rule">Its own rule, or null.</param>
/// <param name="IsArchived">Whether it stands there no more.</param>
/// <param name="IsTakenDown">Whether it was taken down: only the gym's people and whoever added it are shown it.</param>
/// <param name="Place">Its place on the gym's map as it was tapped, or null.</param>
/// <param name="Tags">Its styles and hold types.</param>
/// <param name="Level">Its level while the gym's own grades are on, else null.</param>
public sealed record SectionBoulderView(
    Guid Id, string Name, string? Grade, string? HoldColor, DateOnly? SetOn, string? Rule, bool IsArchived, bool IsTakenDown,
    SectionBoulderPlace? Place = null, SectionBoulderTags? Tags = null, BoulderLevel? Level = null);
