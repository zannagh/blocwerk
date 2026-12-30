// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;
using Blocwerk.Core.Gyms.Levels;

namespace Blocwerk.Web.Controllers;

/// <summary>One boulder on a gym's map for the companion app (<see cref="GymMapBoulder"/> with names for its tags).</summary>
/// <param name="Id">The boulder.</param>
/// <param name="SectionId">Its section.</param>
/// <param name="Name">Its name, or its colour's.</param>
/// <param name="Grade">Its grade as a Font label, or null.</param>
/// <param name="HoldColor">The key of its hold colour, or null.</param>
/// <param name="SetOn">The day it was set, or null.</param>
/// <param name="Place">Its place as it was tapped, or null.</param>
/// <param name="MyBest">The caller's best result on it, or null.</param>
/// <param name="Tags">Its styles and hold types.</param>
/// <param name="Level">Its level in the gym's own grades; null while they are off.</param>
public sealed record DeviceGymMapBoulder(
    Guid Id, Guid SectionId, string Name, string? Grade, string? HoldColor, DateOnly? SetOn, SectionBoulderPlace? Place,
    string? MyBest, DeviceSectionTags? Tags, BoulderLevel? Level = null)
{
    /// <summary>The app's shape of <paramref name="boulder"/>.</summary>
    public static DeviceGymMapBoulder From(GymMapBoulder boulder) => new(
        boulder.Id, boulder.SectionId, boulder.Name, boulder.Grade, boulder.HoldColor, boulder.SetOn, boulder.Place,
        boulder.MyBest, DeviceSectionTags.From(boulder.Tags), boulder.Level);
}
