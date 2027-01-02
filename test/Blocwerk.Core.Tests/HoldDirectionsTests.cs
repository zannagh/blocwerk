// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Numerics;
using Blocwerk.Core.Directions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;

namespace Blocwerk.Core.Tests;

/// <summary>Which direction counts for a hold (<see cref="HoldDirections"/>): the shape's, turned as the hold is, or the wall's.</summary>
public sealed class HoldDirectionsTests
{
    private static readonly Guid Frame = Guid.NewGuid();
    private static readonly PhotoSize Photo = new(4000, 3000);
    private static readonly Vector3 Down = new(0, -1, 0);

    /// <summary>A hold with a wall arrow to the left, turned 0 degrees on the shape's frame.</summary>
    private static readonly StoredDirections Stored = new(-0.02, 0, null, null, 0, Frame, Radius: 0.02);

    [Fact]
    public void WithoutAShape_TheStoredValuesCount()
    {
        var counted = HoldDirections.Of(Stored with { SqueezeDx = 0.01, SqueezeDy = 0.02 });

        Assert.Equal((-0.02, 0.0, DirectionSource.Wall), (counted.Pull!.Dx, counted.Pull.Dy, counted.From));
        Assert.Equal((0.01, 0.02, DirectionSource.Wall), (counted.Squeeze!.Dx, counted.Squeeze.Dy, counted.SqueezeFrom));
        Assert.False(counted.UsesShape);
        var empty = HoldDirections.Of(new StoredDirections(null, null, null, null));
        Assert.Equal((null, DirectionSource.None, null, DirectionSource.None), (empty.Pull, empty.From, empty.Squeeze, empty.SqueezeFrom));
    }

    [Theory]
    [InlineData(0, 0.0, 0.04 * 4 / 3)]
    [InlineData(90, 0.04, 0.0)]
    [InlineData(180, 0.0, -0.04 * 4 / 3)]
    [InlineData(270, -0.04, 0.0)]
    public void TheShapesDirection_IsTurnedCounterclockwise_AndPutOnThePhoto(double turn, double dx, double dy)
    {
        var counted = HoldDirections.Of(Stored with { TurnDeg = turn }, Shape(Down), Photo);

        Assert.Equal(DirectionSource.Scan, counted.From);
        Assert.Equal(dx, counted.Pull!.Dx, 9);
        Assert.Equal(dy, counted.Pull.Dy, 9);
    }

    [Fact]
    public void TheWallArrowCounts_WhenChosen_WithoutATurn_WithAnotherFrame_OrWithoutAPhoto()
    {
        var shape = Shape(Down);
        CountedDirections[] all =
        [
            HoldDirections.Of(Stored with { UseWallArrow = true }, shape, Photo),
            HoldDirections.Of(Stored with { TurnDeg = null }, shape, Photo),
            HoldDirections.Of(Stored with { TurnFrameId = Guid.NewGuid() }, shape, Photo),
            HoldDirections.Of(Stored with { TurnFrameId = null }, shape, Photo),
            HoldDirections.Of(Stored, shape),
        ];

        Assert.All(all, counted => Assert.Equal((-0.02, DirectionSource.Wall), (counted.Pull!.Dx, counted.From)));
    }

    [Theory]
    [InlineData(0.34f, DirectionSource.Wall)]
    [InlineData(0.36f, DirectionSource.Scan)]
    public void ADirectionPointingMostlyIntoTheWall_IsNotDrawn(float inPlane, DirectionSource from)
    {
        var way = new Vector3(0, -inPlane, -MathF.Sqrt(1 - (inPlane * inPlane)));

        Assert.Equal(from, HoldDirections.Of(Stored, Shape(way), Photo).From);
    }

    [Fact]
    public void APinch_SqueezesAlongTheLineBetweenItsSurfaces_WithOneSign()
    {
        var shape = Shape(Down, pinch: (new Vector3(-1, 0, 0.2f), new Vector3(1, 0, 0.2f)));

        var flat = HoldDirections.Of(Stored, shape, Photo);
        var turned = HoldDirections.Of(Stored with { TurnDeg = 90 }, shape, Photo);

        Assert.Equal(DirectionSource.Scan, flat.SqueezeFrom);
        Assert.Equal((0.04, 0.0), (Math.Round(flat.Squeeze!.Dx, 9), Math.Round(flat.Squeeze.Dy, 9)));
        Assert.Equal(0.0, turned.Squeeze!.Dx, 9);
        Assert.Equal(0.04 * 4 / 3, turned.Squeeze.Dy, 9);
    }

    [Theory]
    [InlineData(HoldForHand.NotSaid, HoldForHand.Left, HoldForHand.Left)]
    [InlineData(HoldForHand.Right, HoldForHand.Left, HoldForHand.Right)]
    [InlineData(HoldForHand.Both, HoldForHand.NotSaid, HoldForHand.Both)]
    public void TheWallsHandComesFirst_ThenTheShapes(HoldForHand wall, HoldForHand shape, HoldForHand shown)
    {
        var counted = HoldDirections.Of(Stored with { ForHand = wall }, Shape(Down) with { Hand = shape }, Photo);

        Assert.Equal(shown, counted.Hand);
    }

    [Theory]
    [InlineData(370, 10)]
    [InlineData(-90, 270)]
    [InlineData(-1e-15, 0)]
    public void ATurn_IsStoredFromZeroToUnder360(double given, double stored)
    {
        var hold = new Hold();

        hold.SetTurn(given, Frame);

        Assert.Equal((stored, Frame), (hold.TurnDeg!.Value, hold.TurnFrameId!.Value));
        Assert.Throws<ArgumentException>(() => hold.SetTurn(double.PositiveInfinity));
        hold.SetTurn(null, Frame);
        Assert.Equal((null, null), (hold.TurnDeg, hold.TurnFrameId));
    }

    private static ShapeDirection Shape(Vector3 pull, (Vector3 First, Vector3 Second)? pinch = null) =>
        new(Frame, pull, pinch, HoldForHand.NotSaid);
}
