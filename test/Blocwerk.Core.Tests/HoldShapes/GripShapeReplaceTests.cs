// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Numerics;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services.HoldProducts.Grips;
using Blocwerk.Core.Tests.WallProducts;
using SkiaSharp;
using static Blocwerk.Core.Tests.WallProducts.WallProductScene;

namespace Blocwerk.Core.Tests.HoldShapes;

/// <summary>What happens to frame and grips when a shape is linked, replaced or taken over by an administrator.</summary>
public sealed class GripShapeReplaceTests
{
    [Fact]
    public async Task TheSameFileAgain_AndTheShapeCutAgain_KeepFrameAndGrips()
    {
        using var s = await HoldModelScene.CreateAsync();
        await LinkAsync(s, s.WallId, TestShape.Glb());
        var first = (await s.RowAsync(s.WallId))!;
        var grips = await s.PaintAsync(s.WallId);

        await LinkAsync(s, s.WallId, TestShape.Glb());
        var same = (await s.RowAsync(s.WallId))!;
        await LinkAsync(s, s.WallId, TestShape.Glb(cells: 27, color: SKColors.Blue));
        var cut = (await s.RowAsync(s.WallId))!;

        Assert.NotEqual(Guid.Empty, first.FrameId);
        Assert.Equal((first.FrameId, true), (same.FrameId, GripJson.Same(same.Grips, grips)));
        Assert.Equal((first.FrameId, true), (cut.FrameId, GripJson.Same(cut.Grips, grips)));
        Assert.NotEqual(first.Sha256, cut.Sha256);
    }

    [Fact]
    public async Task AMovedShape_StartsAnew_WithoutGrips()
    {
        using var s = await HoldModelScene.CreateAsync();
        await LinkAsync(s, s.WallId, TestShape.Glb());
        var first = (await s.RowAsync(s.WallId))!;
        await s.PaintAsync(s.WallId);

        await LinkAsync(s, s.WallId, TestShape.Glb(Matrix4x4.CreateRotationZ(1)));

        var moved = (await s.RowAsync(s.WallId))!;
        Assert.NotEqual(first.FrameId, moved.FrameId);
        Assert.Null(moved.Grips);
    }

    [Fact]
    public async Task TheSameFileOnAnotherWall_IsTheSameFrame_WithoutThatWallsGrips()
    {
        using var s = await HoldModelScene.CreateAsync();
        await LinkAsync(s, s.WallId, TestShape.Glb());
        await s.PaintAsync(s.WallId);

        await LinkAsync(s, s.Wall.OtherWallId, TestShape.Glb());

        var (one, other) = ((await s.RowAsync(s.WallId))!, (await s.RowAsync(s.Wall.OtherWallId))!);
        Assert.Equal(one.FrameId, other.FrameId);
        Assert.Null(other.Grips);
    }

    [Fact]
    public async Task TheSharedFileLinkedAgain_DropsTheWallsOwn_AndAnotherCutOfItKeepsTheSharedGrips()
    {
        using var s = await HoldModelScene.CreateAsync();
        var shared = await SharedWithGripsAsync(s);
        await LinkAsync(s, s.Wall.OtherWallId, TestShape.Glb(color: SKColors.Blue));
        var own = (await s.RowAsync(s.Wall.OtherWallId))!;

        Assert.Equal(shared.FrameId, own.FrameId);
        Assert.True(GripJson.Same(shared.Grips, own.Grips));

        await LinkAsync(s, s.Wall.OtherWallId, TestShape.Glb());

        Assert.Null(await s.RowAsync(s.Wall.OtherWallId));
    }

    [Fact]
    public async Task TakingOver_KeepsAnotherWallsDifferingGrips()
    {
        using var s = await HoldModelScene.CreateAsync();
        await LinkAsync(s, s.WallId, TestShape.Glb());
        await LinkAsync(s, s.Wall.OtherWallId, TestShape.Glb());
        var left = await s.PaintAsync(s.WallId);
        var right = await s.PaintAsync(s.Wall.OtherWallId, HoldForHand.Right);

        await TakeOverAsync(s, s.WallId);

        Assert.True(GripJson.Same(left, (await s.RowAsync(null))!.Grips));
        Assert.True(GripJson.Same(right, (await s.RowAsync(s.Wall.OtherWallId))?.Grips));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TakingOver_DropsAnotherWallsRow_ThatSaysNothingMore(bool painted)
    {
        using var s = await HoldModelScene.CreateAsync();
        await LinkAsync(s, s.WallId, TestShape.Glb());
        await LinkAsync(s, s.Wall.OtherWallId, TestShape.Glb());
        await s.PaintAsync(s.WallId);
        if (painted)
        {
            await s.PaintAsync(s.Wall.OtherWallId);
        }

        await TakeOverAsync(s, s.WallId);

        Assert.Null(await s.RowAsync(s.Wall.OtherWallId));
    }

    private static Task LinkAsync(HoldModelScene s, Guid wallId, byte[] glb) => s.Service().SetModelAsync(wallId, s.ProductId, A, glb);

    private static async Task<Entities.HoldProductModel> SharedWithGripsAsync(HoldModelScene s)
    {
        await LinkAsync(s, s.WallId, TestShape.Glb());
        await s.PaintAsync(s.WallId);
        await TakeOverAsync(s, s.WallId);
        return (await s.RowAsync(null))!;
    }

    private static async Task TakeOverAsync(HoldModelScene s, Guid wallId)
    {
        var admin = await HoldModelServiceTests.AdminAsync(s);
        var row = (await s.RowAsync(wallId))!;
        await admin.TakeOverModelAsync(row.Id, row.Version);
    }
}
