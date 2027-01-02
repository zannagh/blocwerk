// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services.HoldProducts.Shapes;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services.HoldProducts.Grips;

/// <summary>The frame of the shape a wall shows for a hold: a turn is set on that frame.</summary>
internal static class ShownShape
{
    /// <summary>The frame, or null when the hold shows no shape.</summary>
    public static async Task<Guid?> FrameAsync(BlocwerkDbContext db, Hold hold)
    {
        if (hold.HoldProductId is not { } product)
        {
            return null;
        }

        var key = hold.SetMemberId ?? Guid.Empty;
        var rows = await db.HoldProductModels.AsNoTracking()
            .Where(m => m.ProductId == product && m.SetMemberId == key && (m.WallId == hold.WallId || m.WallId == null))
            .ToListAsync();
        var row = rows.FirstOrDefault(m => m.WallId is not null);
        if (row is null && (await HoldModelViews.SharedShownAsync(db, hold.WallId, [product], CancellationToken.None)).Count > 0)
        {
            row = rows.FirstOrDefault();
        }

        return row is null ? null : ShapeFrame.Effective(row.FrameId, row.Sha256);
    }
}
