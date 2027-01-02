// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services.HoldProducts.Shapes;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services.HoldProducts.Grips;

/// <summary>
/// Whether an uploaded file stands where the painted shape it replaces does. Decided before anything is locked; the
/// answer holds only for the row as it was then.
/// </summary>
/// <param name="RowId">The shape compared with.</param>
/// <param name="Version">Its version then.</param>
/// <param name="Same">Whether frame and paint still hold.</param>
internal sealed record ShapeComparison(Guid RowId, int Version, bool Same)
{
    /// <summary>Null when there is nothing to compare: no shape shown, the same file, or no grips on it.</summary>
    public static async Task<ShapeComparison?> OfAsync(
        BlocwerkDbContext db, Guid wallId, Guid productId, Guid setMember, byte[] stored, byte[] sha, CancellationToken ct)
    {
        var rows = await db.HoldProductModels.AsNoTracking()
            .Where(m => m.ProductId == productId && m.SetMemberId == setMember && (m.WallId == wallId || m.WallId == null))
            .ToListAsync(ct);
        var replaced = rows.FirstOrDefault(m => m.WallId is not null);
        if (replaced is null && (await HoldModelViews.SharedShownAsync(db, wallId, [productId], ct)).Count > 0)
        {
            replaced = rows.FirstOrDefault();
        }

        if (replaced?.Grips is null || replaced.Sha256.AsSpan().SequenceEqual(sha))
        {
            return null;
        }

        var paint = await PaintOfAsync(db, replaced, ct);
        var same = paint is not null && await GlbRewriteGate.Shared.CompareAsync(
            limited =>
            {
                var mesh = GlbRewriter.Mesh(stored, limited);
                return ShapeFrameRule.Keeps(paint, mesh.Positions, mesh.Indices, limited);
            },
            GlbLimits.MaxReadTime,
            ct);
        return new ShapeComparison(replaced.Id, replaced.Version, same);
    }

    // Null when a named paint is gone: then nothing says where the old surfaces were.
    private static async Task<List<PaintPoint>?> PaintOfAsync(BlocwerkDbContext db, HoldProductModel shape, CancellationToken ct)
    {
        var paint = new List<PaintPoint>();
        foreach (var sha in GripJson.Paints(shape.Grips).Distinct())
        {
            var key = Convert.FromHexString(sha);
            var data = await db.HoldGripPaints.AsNoTracking().Where(p => p.Sha256 == key).Select(p => p.Data).FirstOrDefaultAsync(ct);
            if (data is null || GripPaint.Points(data) is not { } points)
            {
                return null;
            }

            paint.AddRange(points);
        }

        return paint;
    }
}
