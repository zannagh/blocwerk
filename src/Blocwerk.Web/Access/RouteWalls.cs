// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Web.Access;

/// <summary>The walls a request's route names, by the route values that identify one: the ids of rows that live on a wall.</summary>
public static class RouteWalls
{
    private static readonly Dictionary<string, Func<BlocwerkDbContext, Guid, IQueryable<Guid>>> Lookups =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["wallId"] = (db, id) => db.Walls.IgnoreQueryFilters().Where(w => w.Id == id).Select(w => w.Id),
            ["boulderId"] = (db, id) => db.Boulders.Where(b => b.Id == id).Select(b => b.WallId),
            ["commentId"] = (db, id) => db.BoulderComments.Where(c => c.Id == id).Select(c => c.Boulder.WallId),
            ["captureId"] = (db, id) => db.Set<WallCapture>().Where(c => c.Id == id).Select(c => c.WallId),
            ["refreshId"] = (db, id) => db.Set<WallRefresh>().Where(r => r.Id == id).Select(r => r.WallId),
        };

    /// <summary>The route value names that name a wall.</summary>
    public static IReadOnlyCollection<string> Names => Lookups.Keys;

    public static async Task<HashSet<Guid>> OfAsync(BlocwerkDbContext db, RouteValueDictionary values, CancellationToken ct)
    {
        var walls = new HashSet<Guid>();
        foreach (var (name, value) in values)
        {
            if (Lookups.TryGetValue(name, out var lookup) && Guid.TryParse(value?.ToString(), out var id))
            {
                walls.UnionWith(await lookup(db, id).ToListAsync(ct));
            }
        }

        return walls;
    }
}
