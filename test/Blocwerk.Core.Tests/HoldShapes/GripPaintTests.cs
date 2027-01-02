// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Numerics;
using System.Security.Cryptography;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services.HoldProducts.Grips;
using Microsoft.EntityFrameworkCore;
using static Blocwerk.Core.Tests.WallProducts.WallProductScene;

namespace Blocwerk.Core.Tests.HoldShapes;

/// <summary>Paint as bytes, and the sweep of paint no shape names.</summary>
public sealed class GripPaintTests
{
    [Fact]
    public void APaintIsReadBack_ToATenthOfAMillimetre()
    {
        var points = TestShape.Painted();

        var read = GripPaint.Points(TestShape.Paint(points))!;

        Assert.Equal(points.Count, read.Length);
        Assert.All(points.Zip(read), p => Assert.True(Vector3.Distance(p.First, p.Second.Place) < 0.0001f));
    }

    [Fact]
    public void BytesThatAreNoPaint_AreRefused()
    {
        var one = TestShape.Paint([Vector3.Zero]);
        var noNormal = (byte[])one.Clone();
        noNormal.AsSpan(6, 3).Clear();

        Assert.NotNull(GripPaint.Points(one));
        Assert.NotNull(GripPaint.Points(TestShape.Paint(new Vector3[GripPaint.MaxPoints])));
        Assert.Null(GripPaint.Points([]));
        Assert.Null(GripPaint.Points(one.AsSpan(0, 8)));
        Assert.Null(GripPaint.Points([.. one, 0]));
        Assert.Null(GripPaint.Points(noNormal));
        Assert.Null(GripPaint.Points(TestShape.Paint(new Vector3[GripPaint.MaxPoints + 1])));
    }

    [Fact]
    public async Task TheSweep_RemovesOnlyOldPaintNoShapeNames()
    {
        using var s = await HoldModelScene.CreateAsync();
        await s.Service().SetModelAsync(s.WallId, s.ProductId, A, TestShape.Glb());
        await s.Service().SetModelAsync(s.WallId, s.ProductId, B, TestShape.Glb(cells: 10));
        var named = TestShape.Paint(TestShape.Painted());
        var old = TestShape.Paint([Vector3.UnitX * 0.01f]);
        var fresh = TestShape.Paint([Vector3.UnitY * 0.01f]);
        var longAgo = DateTimeOffset.UtcNow - TimeSpan.FromDays(3);
        await using (var db = s.Wall.H.CreateContext())
        {
            db.AddRange(Row(named, longAgo), Row(old, longAgo), Row(fresh, DateTimeOffset.UtcNow));

            // Two shapes name the same paint.
            foreach (var row in await db.HoldProductModels.ToListAsync())
            {
                row.Grips = TestShape.Grips(named);
            }

            await db.SaveChangesAsync();
        }

        Assert.Equal(1, await SweepAsync(s));
        Assert.Equal(new[] { Hex(named), Hex(fresh) }.Order(), (await NamesAsync(s)).Order());

        await s.Service().RemoveModelAsync(s.WallId, s.ProductId, A);
        Assert.Equal(0, await SweepAsync(s));

        await s.Service().RemoveModelAsync(s.WallId, s.ProductId, B);
        Assert.Equal(1, await SweepAsync(s));
        Assert.Equal([Hex(fresh)], await NamesAsync(s));
    }

    [Fact]
    public async Task TheDailySweep_RunsIt()
    {
        using var s = await HoldModelScene.CreateAsync();
        await using (var db = s.Wall.H.CreateContext())
        {
            db.Add(Row(TestShape.Paint(TestShape.Painted()), DateTimeOffset.UtcNow - TimeSpan.FromDays(3)));
            await db.SaveChangesAsync();
        }

        await HoldModelSweeps.RunAsync(s);

        Assert.Empty(await NamesAsync(s));
    }

    private static HoldGripPaint Row(byte[] data, DateTimeOffset touched) =>
        new() { Sha256 = SHA256.HashData(data), Data = data, TouchedAt = touched };

    private static string Hex(byte[] data) => Convert.ToHexStringLower(SHA256.HashData(data));

    private static async Task<int> SweepAsync(HoldModelScene s)
    {
        await using var db = s.Wall.H.CreateContext();
        return await GripPaintUpkeep.SweepAsync(db, TimeSpan.FromDays(1));
    }

    private static async Task<List<string>> NamesAsync(HoldModelScene s)
    {
        await using var db = s.Wall.H.CreateContext();
        return [.. (await db.HoldGripPaints.Select(p => p.Sha256).ToListAsync()).Select(Convert.ToHexStringLower)];
    }
}
