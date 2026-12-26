// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Gyms.Map;
using Blocwerk.Core.Services;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>Each rule of climbing walls, mats, stairs and wall thickness, both ways.</summary>
public sealed class GymMapLayerRulesTests
{
    private static readonly Dictionary<string, (Func<int, GymMapFloor> Make, int Fits, int Breaks, string Message)> Limits = new()
    {
        ["climbing walls"] = (n => Bare() with { Climbing = Many(n, _ => Area()) }, 100, 101, GymMapLayerRules.ClimbingCountMessage),
        ["mats"] = (n => Bare() with { Mats = Many(n, _ => Area()) }, 100, 101, GymMapLayerRules.MatCountMessage),
        ["stairs"] = (n => Bare() with { Stairs = Many(n, _ => Stairs()) }, 100, 101, GymMapLayerRules.StairsCountMessage),
        ["climbing wall points"] = (n => Bare() with { Climbing = [Area(GymMapKit.Square()[..n])] }, 3, 2, GymMapLayerRules.AreaPointsMessage),
        ["mat points"] = (n => Bare() with { Mats = [Area(GymMapKit.Square()[..n])] }, 3, 2, GymMapLayerRules.AreaPointsMessage),
        ["points in an area"] = (n => Bare() with { Mats = [Area(Round(n))] }, 200, 201, GymMapRules.ShapePointsMessage),
        ["points in all"] = (n => Bare() with { Climbing = Many(n / 200, _ => Area(Round(200))), Mats = n % 200 == 0 ? null : [Area(Round(n % 200))] }, 3000, 3003, GymMapRules.PointsMessage),
        ["area inside"] = (n => Bare() with { Climbing = [Area(GymMapKit.Square(x: n))] }, 16, 17, GymMapRules.OutsideMessage),
        ["stairs inside"] = (n => Bare() with { Stairs = [Stairs(x: n)] }, 19, 20, GymMapRules.OutsideMessage),
    };

    public static TheoryData<string> Names => new(Limits.Keys);

    [Theory]
    [MemberData(nameof(Names))]
    public void ARule_HoldsAtItsLimit_AndRefusesBeyondIt(string rule)
    {
        var (make, fits, breaks, message) = Limits[rule];

        GymMapRules.Check(new([make(fits)]));

        Refused(message, make(breaks));
    }

    [Theory]
    [InlineData("0,0 4,0 4,0", GymMapRules.SamePointMessage)]
    [InlineData("0,0 4,4 4,0 0,4", GymMapRules.CrossingMessage)]
    [InlineData("0,0 2,2 4,4", GymMapLayerRules.AreaRoomMessage)]
    public void AnAreaWithABadShape_IsRefused(string corners, string message)
    {
        GymMapPoint[] shape = [.. corners.Split(' ').Select(c => c.Split(',')).Select(c => new GymMapPoint(int.Parse(c[0]), int.Parse(c[1])))];

        Refused(message, Bare() with { Climbing = [Area(shape)] });
        Refused(message, Bare() with { Mats = [Area(shape)] });
    }

    [Theory]
    [InlineData(0.2, 0.2, true)]
    [InlineData(0.199, 1, false)]
    [InlineData(1, 0.199, false)]
    [InlineData(double.NaN, 1, false)]
    public void Stairs_NeedAWidthAndAHeight(double width, double height, bool fits)
    {
        var floor = Bare() with { Stairs = [Stairs() with { Width = width, Height = height }] };

        if (fits)
        {
            GymMapRules.Check(new([floor]));
        }
        else
        {
            Refused(GymMapLayerRules.StairsSizeMessage, floor);
        }
    }

    [Fact]
    public void TurnedStairs_AreMeasuredByTheirTurnedCorners()
    {
        var long_ = Stairs() with { X = 1, Y = 10, Width = 6, Height = 2 };

        Refused(GymMapRules.OutsideMessage, Bare() with { Stairs = [long_] });
        GymMapRules.Check(new([Bare() with { Stairs = [long_ with { Turn = 90 }] }]));
        GymMapRules.Check(new([Bare() with { Stairs = [long_ with { X = 0.995, Turn = 90 }] }]));
        Refused(GymMapRules.OutsideMessage, Bare() with { Stairs = [long_ with { X = 0.98, Turn = 90 }] });
    }

    [Theory]
    [InlineData(double.NaN, 10, 0)]
    [InlineData(10, double.PositiveInfinity, 0)]
    [InlineData(10, 10, double.NaN)]
    [InlineData(10, 10, double.NegativeInfinity)]
    public void StairsWithANumberThatIsNone_AreRefused(double x, double y, double turn) =>
        Refused(GymMapRules.OutsideMessage, Bare() with { Stairs = [Stairs() with { X = x, Y = y, Turn = turn }] });

    [Theory]
    [InlineData(-90, 270)]
    [InlineData(360, 0)]
    [InlineData(725.00049, 5)]
    [InlineData(359.9999, 0)]
    [InlineData(-0.00001, 0)]
    public void ATurn_IsStoredFrom0ToBelow360(double turn, double stored) =>
        Assert.Equal(stored, GymMapRules.Check(new([Bare() with { Stairs = [Stairs() with { Turn = turn }] }])).Floors[0].Stairs![0].Turn);

    [Fact]
    public void NewThings_NeedIdsOfTheirOwn()
    {
        var floor = Bare();

        Refused(GymMapRules.SameIdMessage, floor with { Climbing = [Area() with { Id = floor.Id }] });
        var mat = Area();
        Refused(GymMapRules.SameIdMessage, floor with { Climbing = [mat], Mats = [mat] });
        Refused(GymMapRules.SameIdMessage, floor with { Stairs = [Stairs() with { Id = Guid.Empty }] });
    }

    [Fact]
    public void AThickness_IsThinNormalOrThick()
    {
        var read = JsonSerializer.Deserialize<GymMapLine[]>(
            """[{"points":[],"thickness":"thin"},{"points":[],"thickness":"thick"},{"points":[],"thickness":"normal"}]""",
            JsonSerializerOptions.Web)!;

        Assert.Equal([GymMapThickness.Thin, GymMapThickness.Thick, GymMapThickness.Normal], read.Select(l => l.Thickness!.Value));
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<GymMapLine>("""{"thickness":"huge"}""", JsonSerializerOptions.Web));
        Refused(GymMapLayerRules.ThicknessMessage, Bare() with { Walls = [new(Guid.NewGuid(), [new(1, 1), new(2, 1)], (GymMapThickness)7)] });
    }

    private static void Refused(string message, GymMapFloor floor) =>
        Assert.Equal(message, Assert.Throws<UserFacingException>(() => GymMapRules.Check(new([floor]))).Message);

    private static T[] Many<T>(int count, Func<int, T> make) => [.. Enumerable.Range(0, count).Select(make)];

    private static GymMapFloor Bare() => new(Guid.NewGuid(), "Ground floor", 20, 20, null, [], [], []);

    private static GymMapArea Area(GymMapPoint[]? points = null) => new(Guid.NewGuid(), points ?? GymMapKit.Square());

    private static GymMapStairs Stairs(double x = 5) => new(Guid.NewGuid(), x, 5, 2, 3, 0);

    // Corners of a round shape: as many as asked for, none crossing.
    private static GymMapPoint[] Round(int points) =>
        Many(points, i => new GymMapPoint(10 + (9 * Math.Cos(2 * Math.PI * i / points)), 10 + (9 * Math.Sin(2 * Math.PI * i / points))));
}
