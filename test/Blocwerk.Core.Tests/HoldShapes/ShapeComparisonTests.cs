// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Numerics;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services.HoldProducts;
using Blocwerk.Core.Services.HoldProducts.Grips;
using Blocwerk.Core.Services.HoldProducts.Shapes;
using static Blocwerk.Core.Tests.WallProducts.WallProductScene;

namespace Blocwerk.Core.Tests.HoldShapes;

/// <summary>Comparing an upload with the painted shape it replaces: no shape may make it run on, and it ends in time.</summary>
public sealed class ShapeComparisonTests
{
    [Theory]
    [InlineData(1e9f)]
    [InlineData(int.MaxValue * 0.008f)]
    [InlineData(5f)]
    public async Task AFarReachingTriangle_ComesToAnEnd(float far)
    {
        var cells = new PaintCells(TestShape.Points(TestShape.Painted()));

        var walk = Task.Run(() =>
            cells.Take(new Vector3(0, 0, 0.02f), new Vector3(far, 0, 0.02f), new Vector3(0, far, 0.02f), 0.004f, long.MaxValue, default));

        Assert.Same(walk, await Task.WhenAny(walk, Task.Delay(TimeSpan.FromSeconds(10))));
        await walk;
        Assert.True(cells.Work < 1_000_000, $"{cells.Work}");
    }

    [Theory]
    [InlineData(1e9f)]
    [InlineData(5.1f)]
    [InlineData(float.NaN)]
    public void AShapeLargerThanAHold_OrWithoutNumbers_IsNotTheSame(float far)
    {
        var mesh = TestShape.Mesh();
        mesh.Positions.Add(new Vector3(far, 0, 0));

        Assert.False(ShapeFrameRule.Keeps(TestShape.Points(TestShape.Painted()), mesh.Positions, mesh.Indices));
    }

    [Fact]
    public void WorkAndStop_AreHeeded_InsideOneTriangle()
    {
        var points = TestShape.Points(TestShape.Painted());
        var (a, b, c) = (new Vector3(-2, -2, 0.5f), new Vector3(2, -2, 0.5f), new Vector3(0, 2, -0.5f));
        var cells = new PaintCells(points);

        cells.Take(a, b, c, 0.004f, 5, default);

        Assert.True(cells.Work < 50, $"{cells.Work}");
        Assert.ThrowsAny<OperationCanceledException>(
            () => new PaintCells(points).Take(a, b, c, 0.004f, long.MaxValue, new CancellationToken(canceled: true)));
    }

    [Fact]
    public void AFlankLeaningTheOtherWay_IsNotTheSame_ThoughItsPointsAreNear()
    {
        static float Right(float x, float y) => 0.02f - (2 * x);
        static float Left(float x, float y) => 0.02f + (2 * x);
        var strip = Enumerable.Range(-10, 21).Select(n => n * 0.0002f).Select(x => new Vector3(x, 0, Right(x, 0))).ToList();
        var paint = TestShape.Points(strip, Right);
        var same = TestShape.Mesh(cells: 80, height: Right);
        var other = TestShape.Mesh(cells: 80, height: Left);

        Assert.True(ShapeFrameRule.Keeps(paint, same.Positions, same.Indices));
        Assert.False(ShapeFrameRule.Keeps(paint, other.Positions, other.Indices));
    }

    [Fact]
    public async Task TooSlow_IsNotTheSame_AndABusyGateSaysSo()
    {
        var gate = new GlbRewriteGate(1, TimeSpan.FromMilliseconds(20));

        var slow = gate.CompareAsync(
            ct =>
            {
                // Waits without spinning: the other tests need the processor.
                ct.WaitHandle.WaitOne();
                ct.ThrowIfCancellationRequested();
                return true;
            },
            TimeSpan.FromMilliseconds(500),
            default);
        await Assert.ThrowsAsync<HoldModelBusyException>(() => gate.CompareAsync(_ => true, TimeSpan.FromSeconds(1), default));

        Assert.False(await slow);
        Assert.True(await gate.CompareAsync(_ => true, TimeSpan.FromSeconds(1), default));
    }

    [Fact]
    public async Task APaintedShapeChangedSinceTheComparison_IsNotReplaced()
    {
        using var s = await HoldModelScene.CreateAsync();
        await s.Service().SetModelAsync(s.WallId, s.ProductId, A, TestShape.Glb());
        await s.PaintAsync(s.WallId);
        var own = (await s.RowAsync(s.WallId))!;
        var model = new HoldProductModel { ProductId = s.ProductId, Sha256 = new byte[32] };
        await using var db = s.Wall.H.CreateContext();

        await Assert.ThrowsAsync<WallProductChangedException>(
            () => ShapeInheritance.ApplyAsync(db, model, own, null, null, default));
        await Assert.ThrowsAsync<WallProductChangedException>(
            () => ShapeInheritance.ApplyAsync(db, model, own, null, new ShapeComparison(own.Id, own.Version - 1, true), default));
        await ShapeInheritance.ApplyAsync(db, model, own, null, new ShapeComparison(own.Id, own.Version, true), default);

        Assert.Equal(own.FrameId, model.FrameId);
    }
}
