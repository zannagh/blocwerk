// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services;

/// <summary>Reading a wall's own styles with a context the caller already has.</summary>
internal static class WallStyleQueries
{
    public static async Task<BoulderStyleCatalog> CatalogAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct = default) =>
        new(await db.WallStyles.AsNoTracking()
            .Where(s => s.WallId == wallId)
            .Select(s => new WallStyleDefinition(s.Flag, s.Name, s.IsHidden))
            .ToListAsync(ct));

    /// <summary>Refuses a value with a style of another wall's range that <paramref name="wallId"/> does not have.</summary>
    public static async Task EnsureOnWallAsync(BlocwerkDbContext db, Guid wallId, BoulderStyle value)
    {
        if ((value & BoulderStyles.CustomMask) == BoulderStyle.None)
        {
            return;
        }

        var known = (await CatalogAsync(db, wallId)).Own.Aggregate(BoulderStyle.None, (acc, s) => acc | s.Flag);
        if ((value & BoulderStyles.CustomMask & ~known) != BoulderStyle.None)
        {
            throw new UserFacingException("Unknown style.");
        }
    }
}
