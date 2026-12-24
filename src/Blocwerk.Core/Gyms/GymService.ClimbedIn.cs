// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Gyms;

/// <summary>The gyms a person climbs in, by their own climbs.</summary>
public sealed partial class GymService
{
    /// <inheritdoc />
    public async Task<IReadOnlyList<GymView>> ClimbedInAsync(int limit, CancellationToken ct = default)
    {
        limit = Math.Clamp(limit, 1, MaxPageSize);
        var (db, userId) = await OpenReaderAsync(ct);
        await using var held = db;
        if (userId == Guid.Empty)
        {
            return [];
        }

        var last = await LastClimbsAsync(db, userId, ct);
        var ids = last.Keys.ToList();
        var gyms = await Views(db, db.Gyms.Where(g => ids.Contains(g.Id) && !g.IsHidden), userId).ToListAsync(ct);
        return gyms.OrderByDescending(g => last[g.Id]).ThenBy(g => g.Name, StringComparer.Ordinal).ThenBy(g => g.Id).Take(limit).ToList();
    }

    // When the person last climbed in each gym: by grade, on a boulder of its sections or walls, or on TopLogger where the
    // gym is linked to it. One row for each gym, so what is read stays small however much they logged.
    private static async Task<Dictionary<Guid, DateTimeOffset>> LastClimbsAsync(BlocwerkDbContext db, Guid userId, CancellationToken ct)
    {
        var byGrade = await db.GymAscents.Where(a => a.UserId == userId && a.GymId != null)
            .GroupBy(a => a.GymId!.Value).Select(g => new { Gym = g.Key, At = g.Max(a => a.LoggedAt) }).ToListAsync(ct);

        // Without the filters: they leave out every section, and a wall the person is no longer on. Only the gym is taken
        // from it, and only for the person's own climbs.
        var onBoulders = await db.Attempts.IgnoreQueryFilters().Where(a => a.UserId == userId && a.Boulder.Wall.GymId != null)
            .GroupBy(a => a.Boulder.Wall.GymId!.Value).Select(g => new { Gym = g.Key, At = g.Max(a => a.Timestamp) }).ToListAsync(ct);
        var imported = await db.ExternalAscents.Where(a => a.UserId == userId && a.ExternalGymId != null)
            .Join(db.Gyms, a => a.ExternalGymId, g => g.ExternalGymId, (a, g) => new { Gym = g.Id, a.LoggedAt })
            .GroupBy(x => x.Gym).Select(g => new { Gym = g.Key, At = g.Max(x => x.LoggedAt) }).ToListAsync(ct);

        return byGrade.Concat(onBoulders).Concat(imported).GroupBy(x => x.Gym).ToDictionary(g => g.Key, g => g.Max(x => x.At));
    }
}
