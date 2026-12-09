// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services;

/// <summary>Reading a wall's own hold types with a context the caller already has.</summary>
internal static class WallHoldTypeQueries
{
    public static async Task<BoulderHoldTypeCatalog> CatalogAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct = default) =>
        new(await db.WallHoldTypes.AsNoTracking()
            .Where(t => t.WallId == wallId)
            .Select(t => new WallHoldTypeDefinition(t.Flag, t.Name, t.IsHidden))
            .ToListAsync(ct));

    /// <summary>
    /// Refuses newly adding a hold type the wall does not have or has hidden. Bits of <paramref name="already"/> may stay,
    /// so a boulder keeps a type that was hidden after it was tagged.
    /// </summary>
    public static async Task EnsureCanAddAsync(
        BlocwerkDbContext db, Guid wallId, BoulderHoldType value, BoulderHoldType already = BoulderHoldType.None)
    {
        if (BoulderHoldTypes.Normalize(value) != value)
        {
            throw new UserFacingException("Unknown hold type.");
        }

        var added = value & BoulderHoldTypes.CustomMask & ~already;
        if (added == BoulderHoldType.None)
        {
            return;
        }

        var own = (await CatalogAsync(db, wallId)).Own;
        if ((added & ~own.Aggregate(BoulderHoldType.None, (acc, t) => acc | t.Flag)) != BoulderHoldType.None)
        {
            throw new UserFacingException("Unknown hold type.");
        }

        if (own.Any(t => t.Hidden && added.HasFlag(t.Flag)))
        {
            throw new UserFacingException("That hold type is hidden on this wall.");
        }
    }
}
