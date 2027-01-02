// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Numerics;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using static Blocwerk.Core.Tests.WallProducts.WallProductScene;

namespace Blocwerk.Core.Tests.HoldShapes;

/// <summary>The frame a turn is set on: the server gives it, and an echoed turn keeps it.</summary>
public sealed class GripTurnFrameTests
{
    [Fact]
    public async Task ATurn_GetsTheShownShapesFrame_AndTheSameTurnSentBackKeepsIt()
    {
        using var s = await HoldModelScene.CreateAsync();
        await LinkAsync(s, TestShape.Glb());
        var first = (await s.RowAsync(s.WallId))!.FrameId;

        var set = await TurnAsync(s, 10);
        await LinkAsync(s, TestShape.Glb(Matrix4x4.CreateRotationZ(1)));
        var second = (await s.RowAsync(s.WallId))!.FrameId;
        var echoed = await TurnAsync(s, 10);
        var again = await TurnAsync(s, 20);

        Assert.NotEqual(first, second);
        Assert.Equal(first, set.TurnFrameId);
        Assert.Equal(first, echoed.TurnFrameId);
        Assert.Equal(second, again.TurnFrameId);
    }

    [Fact]
    public async Task ATurnOnASharedShape_GetsItsFrame_AndOnNoShapeNone()
    {
        using var s = await HoldModelScene.CreateAsync();

        Assert.Null((await TurnAsync(s, 10)).TurnFrameId);

        await LinkAsync(s, TestShape.Glb());
        var row = (await s.RowAsync(s.WallId))!;
        var admin = await HoldModelServiceTests.AdminAsync(s);
        await admin.TakeOverModelAsync(row.Id, row.Version);

        Assert.Equal(row.FrameId, (await TurnAsync(s, 30)).TurnFrameId);
    }

    [Fact]
    public async Task AnotherSetHold_WithATurn_GetsThatShapesFrame_EvenForTheSameNumber()
    {
        using var s = await HoldModelScene.CreateAsync();
        await LinkAsync(s, TestShape.Glb());
        await s.Service().SetModelAsync(s.WallId, s.ProductId, B, TestShape.Glb(cells: 10));
        Guid frameOfB;
        await using (var db = s.Wall.H.CreateContext())
        {
            frameOfB = (await db.HoldProductModels.SingleAsync(m => m.SetMemberId == B)).FrameId;
        }

        await TurnAsync(s, 10);
        var moved = await SaveAsync(s, h => h with { SetMember = FieldUpdate<Guid?>.Set(B), Turn = FieldUpdate<double?>.Set(10) });

        Assert.Equal(frameOfB, moved.TurnFrameId);
    }

    private static Task LinkAsync(HoldModelScene s, byte[] glb) => s.Service().SetModelAsync(s.WallId, s.ProductId, A, glb);

    private static Task<Hold> TurnAsync(HoldModelScene s, double turn) =>
        SaveAsync(s, e => e with { Turn = FieldUpdate<double?>.Set(turn) });

    // The first hold of the scene is set hold A.
    private static async Task<Hold> SaveAsync(HoldModelScene s, Func<HoldEdit, HoldEdit> change)
    {
        var hold = s.Wall.Holds[0];
        await s.Wall.H.WallService.UpdateHoldAsync(hold.Id, change(new HoldEdit { X = hold.X, Y = hold.Y, Radius = hold.Radius }));
        await using var db = s.Wall.H.CreateContext();
        return await db.Holds.AsNoTracking().SingleAsync(x => x.Id == hold.Id);
    }
}
