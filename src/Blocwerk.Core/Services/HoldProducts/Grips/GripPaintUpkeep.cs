// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services.HoldProducts.Grips;

/// <summary>
/// Removes paint no shape names. Only rows name a paint: shapes are not in the change journal, so no undo brings one back.
/// </summary>
internal static class GripPaintUpkeep
{
    /// <summary>
    /// Removes what no row names and was not written within <paramref name="grace"/>: whoever names a paint writes it in
    /// the same transaction, so one being named right now is too fresh to go.
    /// </summary>
    public static async Task<int> SweepAsync(BlocwerkDbContext db, TimeSpan grace, CancellationToken ct = default)
    {
        var cutoff = DateTimeOffset.UtcNow - grace;
        var grips = await db.HoldProductModels.IgnoreQueryFilters().AsNoTracking()
            .Where(m => m.Grips != null).Select(m => m.Grips).ToListAsync(ct);
        var named = grips.SelectMany(GripJson.Paints).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var paints = await db.HoldGripPaints.AsNoTracking().Select(p => new { p.Sha256, p.TouchedAt }).ToListAsync(ct);
        var gone = 0;
        foreach (var paint in paints.Where(p => p.TouchedAt <= cutoff && !named.Contains(Convert.ToHexStringLower(p.Sha256))))
        {
            // The stamp as read: a paint written again meanwhile stays.
            gone += await db.HoldGripPaints.Where(p => p.Sha256 == paint.Sha256 && p.TouchedAt == paint.TouchedAt)
                .ExecuteDeleteAsync(ct);
        }

        return gone;
    }
}
