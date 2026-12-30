// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Gyms.Levels;

namespace Blocwerk.Web.Controllers;

/// <summary>A boulder in a gym's section as the companion app lists it. It names nobody.</summary>
/// <param name="Id">The boulder.</param>
/// <param name="Name">Its name, or its colour's.</param>
/// <param name="Grade">Its grade as a Font label, or null; the app shows it in the scale of the profile.</param>
/// <param name="HoldColor">The key of its hold colour (<see cref="SectionColors.Keys"/>), or null.</param>
/// <param name="SetOn">The day it was set, or null.</param>
/// <param name="Rule">Its own rule, or null.</param>
/// <param name="IsTakenDown">Whether it was taken down: only the gym's people and whoever added it are answered it.</param>
/// <param name="MyBest">The caller's best result on it, Attempt, Send or Flash; null when they have not logged it.</param>
/// <param name="Tags">Its styles and hold types.</param>
/// <param name="Level">Its level in the gym's own grades; null while they are off.</param>
/// <param name="Place">Its place on the gym's map as it was tapped, or null.</param>
public sealed record DeviceSectionBoulder(
    Guid Id, string Name, string? Grade, string? HoldColor, DateOnly? SetOn, string? Rule, bool IsTakenDown, string? MyBest,
    DeviceSectionTags? Tags = null, BoulderLevel? Level = null, SectionBoulderPlace? Place = null)
{
    /// <summary>The app's shape of <paramref name="boulder"/>, with the caller's own best result on it.</summary>
    public static DeviceSectionBoulder From(SectionBoulderView boulder, AttemptType? best) => new(
        boulder.Id, boulder.Name, boulder.Grade, boulder.HoldColor, boulder.SetOn, boulder.Rule, boulder.IsTakenDown, best?.ToString(),
        DeviceSectionTags.From(boulder.Tags), boulder.Level, boulder.Place);
}
