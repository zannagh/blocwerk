// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.ScanCarry;
using Blocwerk.Core.Services;

namespace Blocwerk.Core.Tests.ScanCarry;

/// <summary>A pair is clear only when spot, outline and colour all fit; anything unknown is not clear.</summary>
public class ScanSamePlaceTests
{
    private static readonly (int Width, int Height) Photo = (4000, 3000);

    [Fact]
    public void TheSameSpotOutlineAndColour_IsClear() => Assert.True(Clear(new Hold { X = 0.501, Y = 0.5, Radius = 0.011 }));

    [Theory]
    [InlineData(0.504, 0.01, 5.0)]
    [InlineData(0.5, 0.02, 5.0)]
    [InlineData(0.5, 0.005, 5.0)]
    [InlineData(0.5, 0.01, 26.0)]
    [InlineData(0.5, 0.01, null)]
    public void FurtherAway_AnotherSize_OrAnotherOrUnknownColour_IsNotClear(double x, double radius, double? colour) =>
        Assert.False(Clear(new Hold { X = x, Y = 0.5, Radius = radius }, colour));

    [Fact]
    public void WithoutAnExpectedSpotOrAPhotoSize_IsNotClear()
    {
        var (old, now) = (Old(), new Hold { X = 0.5, Y = 0.5, Radius = 0.01 });

        Assert.False(ScanSamePlace.IsClear(old, null, null, now, Photo, 5));
        Assert.False(ScanSamePlace.IsClear(old, new HoldPositionNorm(0.5, 0.5), null, now, null, 5));
    }

    [Fact]
    public void AnExpectedOutlineOfAnotherShape_IsNotClear()
    {
        List<HoldPositionNorm> sliver = [new(0.45, 0.499), new(0.55, 0.499), new(0.55, 0.501), new(0.45, 0.501)];

        Assert.False(Clear(new Hold { X = 0.5, Y = 0.5, Radius = 0.01 }, outline: sliver));
    }

    private static Hold Old() => new() { X = 0.2, Y = 0.2, Radius = 0.01 };

    private static bool Clear(Hold now, double? colour = 5, IReadOnlyList<HoldPositionNorm>? outline = null) =>
        ScanSamePlace.IsClear(Old(), new HoldPositionNorm(0.5, 0.5), outline, now, Photo, colour);
}
