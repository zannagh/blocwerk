// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;

namespace Blocwerk.Web.Controllers;

/// <summary>What the companion app sends about a boulder in a section: to add one, or what it is from now on.</summary>
/// <param name="ClientRequestId">The app's replay key for an add; a change takes none.</param>
/// <param name="Grade">
/// A Font or V grade. Left out of a change without <paramref name="LevelId"/>, the grade stays; beside a level it is the
/// boulder's own, and left out the boulder has only the level's rough one.
/// </param>
/// <param name="HoldColor">One of <see cref="SectionColors.Keys"/>.</param>
/// <param name="Name">A name, or null: it is then called by its colour.</param>
/// <param name="SetOn">The day it was set, or null.</param>
/// <param name="Rule">A rule of its own, or null.</param>
/// <param name="Styles">The gym's word on its styles, only from the people who run it; left out, they stay.</param>
/// <param name="HoldTypes">The gym's word on its hold types, likewise.</param>
/// <param name="LevelId">
/// One of the gym's own grades. Send it in a change only when the person picked a level: left out, the level stays.
/// </param>
/// <param name="Place">Its place on the gym's map, a point inside its section as the published map draws it. Left out of a change, it stays.</param>
/// <param name="ClearPlace">True in a change takes the boulder off the map; not read beside a place.</param>
public sealed record DeviceSectionBoulderRequest(
    Guid? ClientRequestId, string? Grade, string? HoldColor, string? Name, DateOnly? SetOn, string? Rule,
    IReadOnlyList<string?>? Styles = null, IReadOnlyList<string?>? HoldTypes = null, Guid? LevelId = null,
    SectionBoulderPlace? Place = null, bool ClearPlace = false)
{
    /// <summary>The service's shape; a colour left out is one that is not offered.</summary>
    public SectionBoulderInput ToInput() => new(
        Grade, HoldColor ?? string.Empty, Name, SetOn, Rule,
        Place: Place is not null || ClearPlace ? new SectionBoulderPlaceChange(Place) : null,
        Styles: DeviceStyleChoice.ReadStyles(Styles), HoldTypes: DeviceStyleChoice.ReadHoldTypes(HoldTypes),
        LevelId: LevelId);
}
