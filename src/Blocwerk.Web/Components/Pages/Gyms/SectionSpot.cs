// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms.Map;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>A section as the published map draws it, with the floor it is on: where a boulder's place can be tapped.</summary>
/// <param name="Floor">The floor.</param>
/// <param name="SectionId">The section, one of the floor's drawn ones.</param>
public sealed record SectionSpot(GymMapFloor Floor, Guid SectionId)
{
    /// <summary>Gets the section's corners.</summary>
    internal IReadOnlyList<GymMapPoint> Shape => Floor.Sections.First(s => s.Id == SectionId).Points!;

    // An extra on the form: whatever goes wrong, a boulder is added and changed as without a map.
    internal static async Task<SectionSpot?> ReadAsync(IGymMapService maps, Guid gymId, Guid sectionId, ILogger log)
    {
        try
        {
            var map = await maps.PublishedAsync(gymId);
            var floor = map?.Floors.FirstOrDefault(f => f.Sections.Any(s => s.Id == sectionId && s.Points is not null));
            return floor is null ? null : new SectionSpot(floor, sectionId);
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "Could not read the map of gym {GymId}", gymId);
            return null;
        }
    }
}
