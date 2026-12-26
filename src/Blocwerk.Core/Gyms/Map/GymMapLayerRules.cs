// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using static Blocwerk.Core.Gyms.Map.GymMapRules;

namespace Blocwerk.Core.Gyms.Map;

/// <summary>What a floor's climbing walls, mats, stairs and wall thickness may be.</summary>
public static class GymMapLayerRules
{
    public const int MaxClimbingPerFloor = 100;
    public const int MaxMatsPerFloor = 100;
    public const int MaxStairsPerFloor = 100;
    public const double MinStairsSize = 0.2;

    public const string ClimbingCountMessage = "A floor can have at most 100 climbing walls.";
    public const string MatCountMessage = "A floor can have at most 100 mats.";
    public const string StairsCountMessage = "A floor can have at most 100 stairs.";
    public const string StairsSizeMessage = "Stairs need a width and a height of at least 0.2.";
    public const string AreaPointsMessage = "A climbing wall or a mat needs at least 3 points.";
    public const string AreaRoomMessage = "A climbing wall or a mat needs some room inside.";
    public const string ThicknessMessage = "A wall line is thin, normal or thick.";

    // How far a turned corner may stick out, for what turning loses in the last digits.
    private const double Tolerance = 0.01;

    internal static IEnumerable<GymMapArea> Areas(GymMapFloor floor) => (floor.Climbing ?? []).Concat(floor.Mats ?? []);

    internal static IEnumerable<Guid> Ids(GymMapFloor floor) =>
        Areas(floor).Select(a => a.Id).Concat((floor.Stairs ?? []).Select(s => s.Id));

    // Points per shape and inside the floor are checked with the other shapes.
    internal static void Check(GymMapFloor floor)
    {
        Require((floor.Climbing?.Count ?? 0) <= MaxClimbingPerFloor, ClimbingCountMessage);
        Require((floor.Mats?.Count ?? 0) <= MaxMatsPerFloor, MatCountMessage);
        Require((floor.Stairs?.Count ?? 0) <= MaxStairsPerFloor, StairsCountMessage);
        Require(floor.Walls.All(l => l.Thickness is not { } thickness || Enum.IsDefined(thickness)), ThicknessMessage);
        foreach (var area in Areas(floor))
        {
            CheckArea(area.Points);
        }

        foreach (var stairs in floor.Stairs ?? [])
        {
            Require(stairs.Width >= MinStairsSize && stairs.Height >= MinStairsSize, StairsSizeMessage);
            Require(Corners(stairs).All(c => IsNearlyInside(floor, c)), OutsideMessage);
        }
    }

    private static void CheckArea(IReadOnlyList<GymMapPoint> points)
    {
        Require(points.Count >= 3, AreaPointsMessage);
        Require(!GymMapShape.Repeats(points, closed: true), SamePointMessage);
        Require(!GymMapCrossing.Crosses(points), CrossingMessage);
        Require(GymMapShape.Area(points) > MinArea, AreaRoomMessage);
    }

    private static IEnumerable<GymMapPoint> Corners(GymMapStairs stairs)
    {
        var (sin, cos) = Math.SinCos(stairs.Turn * Math.PI / 180);
        var (right, down) = (stairs.Width / 2, stairs.Height / 2);
        return new[] { (-right, -down), (right, -down), (right, down), (-right, down) }
            .Select(c => new GymMapPoint(stairs.X + (c.Item1 * cos) - (c.Item2 * sin), stairs.Y + (c.Item1 * sin) + (c.Item2 * cos)));
    }

    // False for a number that is none, too.
    private static bool IsNearlyInside(GymMapFloor floor, GymMapPoint point) =>
        point.X >= -Tolerance && point.X <= floor.Width + Tolerance && point.Y >= -Tolerance && point.Y <= floor.Height + Tolerance;
}
