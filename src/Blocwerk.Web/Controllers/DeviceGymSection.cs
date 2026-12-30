// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;

namespace Blocwerk.Web.Controllers;

/// <summary>An open section of a gym as the companion app lists it.</summary>
/// <param name="Id">The section.</param>
/// <param name="Name">Its name.</param>
/// <param name="BoulderCount">How many boulders stand there now, as many as its own route answers for this caller.</param>
/// <param name="LastSet">The latest day one of them was set; null when no day is known.</param>
/// <param name="HoldColors">The keys of the hold colours there (<see cref="SectionColors.Keys"/>), in the order a picker offers them.</param>
/// <param name="NextReset">The day the section gets new boulders, by the gym's setting plan; null without a date.</param>
public sealed record DeviceGymSection(Guid Id, string Name, int BoulderCount, DateOnly? LastSet, IReadOnlyList<string> HoldColors, DateOnly? NextReset = null)
{
    /// <summary>The app's shape of <paramref name="section"/>.</summary>
    public static DeviceGymSection From(GymSectionCard section) => new(section.Id, section.Name, section.Boulders, section.LastSet, section.Colors, section.NextReset);
}
