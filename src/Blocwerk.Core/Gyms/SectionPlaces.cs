// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Gyms;

/// <summary>
/// What the place of climbs in a gym is called in somebody's activities: "Blockhaus, Cave" for a section, "Blockhaus" for climbs
/// logged by grade. Such an activity has no wall of its own, so the place comes from its climbs. A context sees no section it did not open, so these are read past the
/// filters, and named for the gyms whose sections the reader may read.
/// </summary>
internal static class SectionPlaces
{
    /// <summary>Names the places of the activities that have climbs in a gym and neither a wall the reader sees nor an outside gym.</summary>
    /// <param name="db">The reader's context; a kiosk's or a visitor's gets no names.</param>
    /// <param name="activities">The reader's own activities, with the walls they see filled in.</param>
    /// <param name="userId">The reader.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>By activity: the gym with its section, the gym alone for several of its sections or climbs by grade, several gyms
    /// one after the other, or null when it has climbs in sections and the reader may read none of its gyms. An activity without
    /// climbs in sections is missing when there is nothing to name.</returns>
    public static async Task<IReadOnlyDictionary<Guid, string?>> NamesAsync(
        BlocwerkDbContext db, IEnumerable<Activity> activities, Guid userId, CancellationToken ct = default)
    {
        var placeless = activities.Where(a => a.Wall is null && a.ExternalGymId is null).Select(a => a.Id).ToList();
        if (placeless.Count == 0)
        {
            return new Dictionary<Guid, string?>();
        }

        var climbed = await db.Attempts.IgnoreQueryFilters()
            .Where(a => a.UserId == userId && a.ActivityId != null && placeless.Contains(a.ActivityId.Value))
            .Join(db.Boulders.IgnoreQueryFilters(), a => a.BoulderId, b => b.Id, (a, b) => new { ActivityId = a.ActivityId!.Value, b.WallId })
            .Join(db.Walls.IgnoreQueryFilters().Where(w => w.Kind == WallKind.Section), c => c.WallId, w => w.Id, (c, w) => new { c.ActivityId, w.Name, w.GymId })
            .Join(db.Gyms.IgnoreQueryFilters(), c => c.GymId, g => g.Id, (c, g) => new { c.ActivityId, Section = (string?)c.Name, GymId = g.Id, Gym = g.Name })
            .Distinct()
            .ToListAsync(ct);

        // By grade: somewhere in the gym, in no section.
        climbed.AddRange(await db.GymAscents
            .Where(a => a.UserId == userId && a.ActivityId != null && placeless.Contains(a.ActivityId.Value))
            .Join(db.Gyms.IgnoreQueryFilters(), a => a.GymId, g => g.Id, (a, g) => new { ActivityId = a.ActivityId!.Value, Section = (string?)null, GymId = g.Id, Gym = g.Name })
            .Distinct()
            .ToListAsync(ct));
        var readable = new HashSet<Guid>();
        foreach (var gymId in climbed.Select(c => c.GymId).Distinct())
        {
            // A deleted gym is nobody's to read, but the person's own log still names what they climbed there.
            if (await GymClimberAccess.MayReadAsync(db, gymId, userId, ct)
                || await db.Gyms.IgnoreQueryFilters().AnyAsync(g => g.Id == gymId && g.RemovedAt != null, ct))
            {
                readable.Add(gymId);
            }
        }

        return climbed.GroupBy(c => c.ActivityId).Where(a => a.Any(c => c.Section is not null || readable.Contains(c.GymId))).ToDictionary(
            a => a.Key,
            a => Label(a.Where(c => readable.Contains(c.GymId)).GroupBy(c => c.GymId).Select(g => (g.First().Gym, g.Select(c => c.Section).ToList()))));
    }

    private static string? Label(IEnumerable<(string Gym, List<string?> Sections)> gyms)
    {
        var names = gyms.Select(g => g.Sections is [{ } only] ? $"{g.Gym}, {only}" : g.Gym).Order(StringComparer.Ordinal).ToList();
        return names.Count == 0 ? null : string.Join(" and ", names);
    }
}
