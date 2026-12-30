// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;
using Blocwerk.Core.Gyms.Levels;

namespace Blocwerk.Web.Controllers;

/// <summary>One boulder on a gym's map for the companion app (<see cref="GymMapBoulder"/> with names for its tags).</summary>
public sealed record DeviceGymMapBoulder(
    Guid Id, Guid SectionId, string Name, string? Grade, string? HoldColor, DateOnly? SetOn, SectionBoulderPlace? Place,
    string? MyBest, DeviceSectionTags? Tags, BoulderLevel? Level = null)
{
    /// <summary>The app's shape of <paramref name="boulder"/>.</summary>
    public static DeviceGymMapBoulder From(GymMapBoulder boulder) => new(
        boulder.Id, boulder.SectionId, boulder.Name, boulder.Grade, boulder.HoldColor, boulder.SetOn, boulder.Place,
        boulder.MyBest, DeviceSectionTags.From(boulder.Tags), boulder.Level);
}
