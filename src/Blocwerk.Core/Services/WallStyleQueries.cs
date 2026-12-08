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

    /// <summary>
    /// Refuses newly adding a style the wall does not have or has hidden. Bits of <paramref name="already"/> may stay,
    /// so a boulder keeps a style that was hidden after it was tagged.
    /// </summary>
    public static async Task EnsureCanAddAsync(
        BlocwerkDbContext db, Guid wallId, BoulderStyle value, BoulderStyle already = BoulderStyle.None)
    {
        var added = value & BoulderStyles.CustomMask & ~already;
        if (added == BoulderStyle.None)
        {
            return;
        }

        var own = (await CatalogAsync(db, wallId)).Own;
        if ((added & ~own.Aggregate(BoulderStyle.None, (acc, s) => acc | s.Flag)) != BoulderStyle.None)
        {
            throw new UserFacingException("Unknown style.");
        }

        if (own.Any(s => s.Hidden && added.HasFlag(s.Flag)))
        {
            throw new UserFacingException("That style is hidden on this wall.");
        }
    }
}
