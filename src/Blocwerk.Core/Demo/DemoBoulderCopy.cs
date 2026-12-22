// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Demo;

/// <summary>
/// The published boulders: name, grade, foot and match rules, styles, hold types, set date (to the day,
/// <see cref="DemoDates"/>), their holds and their variants, set by pseudonyms. The free-text rule stays behind, as it
/// can name people. Drafts, archived and historic boulders stay behind, and so does a boulder that uses a hold the live
/// wall no longer shows. A variant whose parent stays behind becomes a boulder of its own.
/// </summary>
internal static class DemoBoulderCopy
{
    /// <summary>Adds the published boulders of <paramref name="sourceId"/> to the demo wall.</summary>
    /// <param name="db">The copy's context.</param>
    /// <param name="sourceId">The wall copied from.</param>
    /// <param name="demoId">The demo wall.</param>
    /// <param name="holds">The source hold id to demo hold id map.</param>
    /// <param name="people">The copy's pseudonyms.</param>
    /// <param name="dates">The copy's times.</param>
    /// <param name="lookOver">The app admin's choices; a boulder takes its renamed name.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The source boulder id to demo boulder id map.</returns>
    public static async Task<Dictionary<Guid, Guid>> AddAsync(
        BlocwerkDbContext db,
        Guid sourceId,
        Guid demoId,
        Dictionary<Guid, Guid> holds,
        DemoPseudonyms people,
        DemoDates dates,
        DemoLookOver lookOver,
        CancellationToken ct)
    {
        var boulders = (await db.Boulders.AsNoTracking()
                .Where(b => b.WallId == sourceId && !b.IsDraft && !b.IsArchived && !b.IsHistoric)
                .Include(b => b.BoulderHolds)
                .Include(b => b.Setters)
                .OrderBy(b => b.CreatedAt)
                .ToListAsync(ct))
            .Where(b => b.BoulderHolds.All(bh => holds.ContainsKey(bh.HoldId)))
            .ToList();
        var map = boulders.ToDictionary(b => b.Id, _ => Guid.NewGuid());
        foreach (var boulder in boulders)
        {
            var copy = Copy(boulder, map, demoId, people, dates, lookOver);
            db.Boulders.Add(copy);
            db.BoulderHolds.AddRange(boulder.BoulderHolds.Select(bh => new BoulderHold
            {
                BoulderId = copy.Id,
                HoldId = holds[bh.HoldId],
                Type = bh.Type,
                Usage = bh.Usage,
            }));
            db.BoulderSetters.AddRange(boulder.Setters.Select(s => people.For(s.UserId)).Distinct().Select(id => new BoulderSetter
            {
                BoulderId = copy.Id,
                UserId = id,
            }));
        }

        return map;
    }

    private static Boulder Copy(
        Boulder b, Dictionary<Guid, Guid> map, Guid demoId, DemoPseudonyms people, DemoDates dates, DemoLookOver lookOver) => new()
    {
        Id = map[b.Id],
        WallId = demoId,
        Name = lookOver.Name(DemoLookOverKind.BoulderName, b.Name),
        Grade = b.Grade,
        LapGrades = b.LapGrades,
        CreatedByUserId = people.For(b.CreatedByUserId),
        CreatedAt = dates.Blur(b.CreatedAt),
        KickboardFootholdsOn = b.KickboardFootholdsOn,
        HandsFollowFeet = b.HandsFollowFeet,
        FootColorOnly = b.FootColorOnly,
        NoMatch = b.NoMatch,
        PublishedAt = dates.Blur(b.PublishedAt),
        Styles = b.Styles,
        HoldTypes = b.HoldTypes,
        Generation = b.Generation,
        ParentBoulderId = b.ParentBoulderId is { } parent && map.TryGetValue(parent, out var to) ? to : null,
    };
}
