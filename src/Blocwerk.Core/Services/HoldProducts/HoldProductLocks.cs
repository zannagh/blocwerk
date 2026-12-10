// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services.HoldProducts;

/// <summary>
/// Row locks for the shared catalogue's merges and creates, inside the caller's transaction. A merge reads "neither side
/// is merged" and then writes; without the lock two merges at once (A into B and B into A, or A into B and B into C)
/// could both pass that check. Rows are locked in id order, so two lockers never wait for each other in a circle. On
/// SQLite (the tests) a write transaction already runs alone, so there is nothing to lock.
/// </summary>
internal static class HoldProductLocks
{
    public static async Task ProductsAsync(BlocwerkDbContext db, IEnumerable<Guid> ids)
    {
        if (db.Database.IsNpgsql())
        {
            var sorted = ids.Distinct().Order().ToArray();
            await db.Database.ExecuteSqlAsync(
                $"SELECT 1 FROM \"HoldProducts\" WHERE \"Id\" = ANY({sorted}) ORDER BY \"Id\" FOR UPDATE");
        }
    }

    public static async Task ProductsOfManufacturersAsync(BlocwerkDbContext db, IEnumerable<Guid> manufacturerIds)
    {
        if (db.Database.IsNpgsql())
        {
            var sorted = manufacturerIds.Distinct().Order().ToArray();
            await db.Database.ExecuteSqlAsync(
                $"SELECT 1 FROM \"HoldProducts\" WHERE \"ManufacturerId\" = ANY({sorted}) ORDER BY \"Id\" FOR UPDATE");
        }
    }

    public static async Task ManufacturersAsync(BlocwerkDbContext db, IEnumerable<Guid> ids)
    {
        if (db.Database.IsNpgsql())
        {
            var sorted = ids.Distinct().Order().ToArray();
            await db.Database.ExecuteSqlAsync(
                $"SELECT 1 FROM \"HoldManufacturers\" WHERE \"Id\" = ANY({sorted}) ORDER BY \"Id\" FOR UPDATE");
        }
    }
}
