// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;

namespace Blocwerk.Web.Controllers;

/// <summary>One boulder as a section's list answers it, for the write routes: with the caller's own best result on it.</summary>
internal static class DeviceSectionBoulderRow
{
    /// <summary>The row of <paramref name="boulder"/>, which stands or stood in the section.</summary>
    /// <param name="boulders">Reads the caller's results.</param>
    /// <param name="sectionId">The section.</param>
    /// <param name="boulder">The boulder.</param>
    /// <param name="ct">Cancels the read.</param>
    public static async Task<DeviceSectionBoulder> ReadAsync(
        ISectionBoulderService boulders, Guid sectionId, SectionBoulderView boulder, CancellationToken ct) =>
        DeviceSectionBoulder.From(
            boulder,
            (await boulders.ListAsync(sectionId, archived: false, ct))?.Mine.TryGetValue(boulder.Id, out var best) == true ? best : (AttemptType?)null);
}
