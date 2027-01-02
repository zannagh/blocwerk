// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Cryptography;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;
using static Blocwerk.Core.Tests.WallProducts.WallProductScene;

namespace Blocwerk.Core.Tests.HoldShapes;

/// <summary>Grips as if painted, and a wall's shape row as stored.</summary>
internal static class GripScene
{
    /// <summary>Puts one painted grip on the wall's own shape of set hold A, or on everybody's.</summary>
    public static async Task<List<ShapeGrip>> PaintAsync(this HoldModelScene s, Guid? wallId, HoldForHand hand = HoldForHand.Left)
    {
        var paint = TestShape.Paint(TestShape.Painted());
        var grips = TestShape.Grips(paint, hand);
        await using var db = s.Wall.H.CreateContext();
        var sha = SHA256.HashData(paint);
        if (!(await db.HoldGripPaints.Select(p => p.Sha256).ToListAsync()).Any(x => x.SequenceEqual(sha)))
        {
            db.Add(new HoldGripPaint { Sha256 = sha, Data = paint });
        }

        var row = await db.HoldProductModels.SingleAsync(m => m.SetMemberId == A && m.WallId == wallId);
        row.Grips = grips;
        await db.SaveChangesAsync();
        return grips;
    }

    public static async Task<HoldProductModel?> RowAsync(this HoldModelScene s, Guid? wallId)
    {
        await using var db = s.Wall.H.CreateContext();
        return await db.HoldProductModels.AsNoTracking().SingleOrDefaultAsync(m => m.SetMemberId == A && m.WallId == wallId);
    }
}
