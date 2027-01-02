// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Diagnostics;
using System.Numerics;
using Blocwerk.Core.Services.HoldProducts.Grips;
using Blocwerk.Core.Services.HoldProducts.Shapes;

namespace Blocwerk.Core.Tests.HoldShapes;

/// <summary>Whether a replacing shape stands where the old one did (<see cref="ShapeFrameRule"/>).</summary>
[Collection(TimingMeasureCollection.Name)]
public sealed class ShapeFrameRuleTests
{
    [Theory]
    [InlineData(20)]
    [InlineData(31)]
    [InlineData(8)]
    public void TheSameShape_AlsoCutAgain_KeepsTheFrame(int cells) => Assert.True(Keeps(TestShape.Mesh(cells: cells)));

    [Fact]
    public void ASlightlyDifferentCut_StillKeepsIt() =>
        Assert.True(Keeps(TestShape.Mesh(Matrix4x4.CreateTranslation(0.001f, -0.001f, 0.0015f), cells: 27)));

    [Fact]
    public void AShiftedShape_DoesNot()
    {
        Assert.False(Keeps(TestShape.Mesh(Matrix4x4.CreateTranslation(0, 0, 0.008f))));
        Assert.False(Keeps(TestShape.Mesh(Matrix4x4.CreateTranslation(0.025f, 0, 0))));
    }

    [Theory]
    [InlineData(20f)]
    [InlineData(90f)]
    [InlineData(180f)]
    public void ATurnedShape_DoesNot(float degrees) =>
        Assert.False(Keeps(TestShape.Mesh(Matrix4x4.CreateRotationZ(degrees * MathF.PI / 180))));

    [Theory]
    [InlineData(9, true)]
    [InlineData(11, false)]
    public void NineTenthsOfThePointsAreEnough_LessIsNot(int away, bool keeps)
    {
        var painted = TestShape.Painted().Concat(TestShape.Painted()).ToList();
        var paint = painted.Take(100 - away).Concat(painted.Take(away).Select(p => p + new Vector3(0, 0, 0.01f))).ToList();

        var mesh = TestShape.Mesh();

        Assert.Equal(100, paint.Count);
        Assert.Equal(keeps, ShapeFrameRule.Keeps(TestShape.Points(paint), mesh.Positions, mesh.Indices));
    }

    [Fact]
    public void WithoutPaint_OrWithoutATriangle_NothingIsKept()
    {
        var mesh = TestShape.Mesh();

        Assert.False(ShapeFrameRule.Keeps([], mesh.Positions, mesh.Indices));
        Assert.False(ShapeFrameRule.Keeps(TestShape.Points(TestShape.Painted()), [], []));
    }

    [Fact]
    public void AHugeMeshMadeToBeSlow_GivesUpSoon()
    {
        var paint = Enumerable.Range(0, 8000).Select(n => new Vector3((n % 20) * 0.003f, (n / 20 % 20) * 0.003f, n / 400 * 0.003f)).ToList();
        // A slanted triangle through the points' box that faces away from them: each time every point is looked at.
        List<Vector3> corners = [new(-1.2f, -1.2f, -2.25f), new(0, 1.2f, 1.35f), new(1.2f, -1.2f, 0.15f)];
        var indices = Enumerable.Range(0, 900_000).Select(n => n % 3).ToList();
        var watch = Stopwatch.StartNew();

        Assert.False(ShapeFrameRule.Keeps(TestShape.Points(paint), corners, indices));

        Assert.True(watch.Elapsed < TimeSpan.FromSeconds(15), $"took {watch.Elapsed}");
    }

    private static bool Keeps(GlbMesh mesh) => ShapeFrameRule.Keeps(TestShape.Points(TestShape.Painted()), mesh.Positions, mesh.Indices);
}
