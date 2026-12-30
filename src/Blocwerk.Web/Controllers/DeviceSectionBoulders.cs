// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;

namespace Blocwerk.Web.Controllers;

/// <summary>A section of a gym with its boulders as the companion app reads it: those there now, or those that stood there before.</summary>
/// <param name="Id">The section.</param>
/// <param name="Name">Its name.</param>
/// <param name="IsClosed">Whether the section is closed: only the gym's team and app administrators read it then, and nothing new is added.</param>
/// <param name="HasArchive">Whether anything stood there before that the caller may see.</param>
/// <param name="Boulders">The boulders, the latest set first and those without a day last.</param>
/// <param name="MayAdd">Whether the caller may add boulders there now.</param>
/// <param name="MayManage">Whether the caller runs the gym: they rename, close and reset the section.</param>
/// <param name="LastReset">For whoever runs the gym: the reset they can undo; null when there is none, or the section is closed.</param>
/// <param name="Levels">The gym's own grades to add a boulder with, the easiest first; null while they are off.</param>
public sealed record DeviceSectionBoulders(
    Guid Id, string Name, bool IsClosed, bool HasArchive, IReadOnlyList<DeviceSectionBoulder> Boulders,
    bool MayAdd, bool MayManage, SectionLastReset? LastReset,
    IReadOnlyList<DeviceGradeLevel>? Levels = null)
{
    /// <summary>The app's shape of <paramref name="section"/>.</summary>
    public static DeviceSectionBoulders From(SectionBoulderList section) => new(
        section.SectionId,
        section.Name,
        section.IsArchived,
        section.HasArchive,
        section.Boulders.Select(b => DeviceSectionBoulder.From(b, section.Mine.TryGetValue(b.Id, out var best) ? best : (AttemptType?)null)).ToList(),
        section.MayAdd,
        section.MayManage,
        section.LastReset,
        DeviceGradeLevel.Of(section.Levels));
}
