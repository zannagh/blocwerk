// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;

namespace Blocwerk.Web.Components.Pages.Gyms;

/// <summary>A section as it was on a past session's day: what hung there then, standing still or archived since.</summary>
internal static class PastSectionList
{
    /// <summary>Reads the section's standing and archived boulders and keeps the ones that hung that day.</summary>
    /// <param name="boulders">The reader.</param>
    /// <param name="sectionId">The section.</param>
    /// <param name="hung">The boulders of the gym that hung that day.</param>
    /// <returns>The section with those boulders, the latest set first; null when it cannot be read.</returns>
    public static async Task<SectionBoulderList?> ReadAsync(ISectionBoulderService boulders, Guid sectionId, IReadOnlySet<Guid> hung)
    {
        var now = await boulders.ListAsync(sectionId);
        if (now is null)
        {
            return null;
        }

        var archived = now.HasArchive ? await boulders.ListAsync(sectionId, archived: true) : null;
        var then = now.Boulders.Concat(archived?.Boulders ?? [])
            .Where(b => hung.Contains(b.Id))
            .DistinctBy(b => b.Id)
            .OrderBy(b => b.SetOn is null).ThenByDescending(b => b.SetOn)
            .ToList();
        var mine = new Dictionary<Guid, AttemptType>(now.Mine);
        foreach (var (id, best) in archived?.Mine ?? new Dictionary<Guid, AttemptType>())
        {
            mine.TryAdd(id, best);
        }

        return now with { Boulders = then, Mine = mine };
    }
}
