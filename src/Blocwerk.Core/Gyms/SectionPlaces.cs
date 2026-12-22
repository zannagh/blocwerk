// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Gyms;

/// <summary>
/// What a gym's section is called away from its own pages, as in somebody's list of activities: "Blockhaus, Cave". A context
/// sees no section it did not open, so these are read past the filters, for the gyms whose sections the reader may read.
/// </summary>
internal static class SectionPlaces
{
    /// <summary>Names the sections among the places of some activities.</summary>
    /// <param name="db">The reader's context; a kiosk's or a visitor's gets no names.</param>
    /// <param name="activities">The activities, with the walls the reader sees filled in.</param>
    /// <param name="userId">The reader.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The names by section; what is no section, or not the reader's to see, is missing.</returns>
    public static async Task<IReadOnlyDictionary<Guid, string>> NamesAsync(
        BlocwerkDbContext db, IEnumerable<Activity> activities, Guid userId, CancellationToken ct = default)
    {
        var unnamed = activities.Where(a => a.Wall is null && a.WallId is not null).Select(a => a.WallId!.Value).Distinct().ToList();
        if (unnamed.Count == 0)
        {
            return new Dictionary<Guid, string>();
        }

        var sections = await db.Walls.IgnoreQueryFilters().AsNoTracking()
            .Where(w => unnamed.Contains(w.Id) && w.Kind == WallKind.Section && w.GymId != null)
            .Join(db.Gyms.IgnoreQueryFilters(), w => w.GymId, g => g.Id, (w, g) => new { w.Id, w.Name, GymId = g.Id, Gym = g.Name })
            .ToListAsync(ct);
        var names = new Dictionary<Guid, string>();
        foreach (var gym in sections.GroupBy(s => s.GymId))
        {
            if (!await GymClimberAccess.MayReadAsync(db, gym.Key, userId, ct))
            {
                continue;
            }

            foreach (var section in gym)
            {
                names[section.Id] = $"{section.Gym}, {section.Name}";
            }
        }

        return names;
    }
}
