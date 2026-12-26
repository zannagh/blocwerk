// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text;
using Blocwerk.Core.Moderation;
using Blocwerk.Core.Services;

namespace Blocwerk.Core.Gyms.Map;

/// <summary>What a map may hold.</summary>
public static class GymMapRules
{
    public const int MaxFloors = 20;
    public const int FloorNameMaxLength = 40;
    public const int LabelMaxLength = 40;
    public const double MinSize = 1;
    public const double MaxSize = 500;
    public const int MaxPointsPerShape = 200;
    public const int MaxPoints = 3000;
    public const int MaxSections = 200;
    public const int MaxWallLinesPerFloor = 100;
    public const int MaxLabelsPerFloor = 100;
    public const int MaxBytes = 256 * 1024;

    public const string FloorCountMessage = "A map needs at least one floor and at most 20.";
    public const string FloorNameMessage = "A floor needs a name of at most 40 characters.";
    public const string SameFloorNameMessage = "Two floors can't have the same name.";
    public const string SizeMessage = "A floor is between 1 and 500 wide and high.";
    public const string ShapePointsMessage = "A shape can have at most 200 points.";
    public const string TooFewPointsMessage = "An outline or a section needs at least 3 points, a wall line at least 2.";
    public const string PointsMessage = "The map can have at most 3000 points.";
    public const string SectionCountMessage = "The map can have at most 200 sections.";
    public const string WallLineCountMessage = "A floor can have at most 100 wall lines.";
    public const string LabelCountMessage = "A floor can have at most 100 labels.";
    public const string SameIdMessage = "Two things on the map have the same id.";
    public const string SameSectionMessage = "A section can be on the map only once.";
    public const string LabelTextMessage = "A label needs a text of at most 40 characters.";
    public const string OutsideMessage = "Everything on a floor has to be inside it.";
    public const string CrossingMessage = "The lines of a shape can't cross.";
    public const string TooBigMessage = "The map is too large.";
    public const string SamePointMessage = "Two points can't be in the same place.";
    public const string NoRoomMessage = "A section needs some room inside.";
    public const double MinArea = 0.01;
    public const string RemovedTargetMessage = "Boulders can't move to a section that is removed as well.";

    /// <summary>The map as it is stored: texts trimmed, sizes and points rounded.</summary>
    /// <exception cref="UserFacingException">It breaks a rule.</exception>
    public static GymMapDocument Check(GymMapDocument document)
    {
        var map = GymMapCleaning.Clean(document);
        Require(map.Floors.Count is >= 1 and <= MaxFloors, FloorCountMessage);
        Require(map.Floors.Select(f => f.Name).Distinct(StringComparer.OrdinalIgnoreCase).Count() == map.Floors.Count, SameFloorNameMessage);
        CheckIds(map);
        CheckRemovals(map);
        foreach (var floor in map.Floors)
        {
            CheckFloor(floor);
        }

        Require(map.Floors.Sum(f => f.Sections.Count) <= MaxSections, SectionCountMessage);
        Require(map.Floors.SelectMany(Shapes).Sum(s => s.Count) <= MaxPoints, PointsMessage);
        Require(Encoding.UTF8.GetByteCount(GymMapJson.Write(map)) <= MaxBytes, TooBigMessage);
        return map;
    }

    // False for a number that is none, too.
    internal static bool IsInside(GymMapFloor floor, double x, double y) => x >= 0 && x <= floor.Width && y >= 0 && y <= floor.Height;

    internal static void Require(bool holds, string message)
    {
        if (!holds)
        {
            throw new UserFacingException(message);
        }
    }

    private static void CheckIds(GymMapDocument map)
    {
        var sections = map.Floors.SelectMany(f => f.Sections).Select(s => s.Id).ToList();
        Require(sections.Distinct().Count() == sections.Count, SameSectionMessage);
        var ids = map.Floors
            .SelectMany(f => f.Walls.Select(l => l.Id).Concat(f.Labels.Select(l => l.Id)).Concat(GymMapLayerRules.Ids(f)).Append(f.Id))
            .Concat(sections).ToList();
        Require(ids.Distinct().Count() == ids.Count && !ids.Contains(Guid.Empty), SameIdMessage);
    }

    // A section that is removed is on no floor; whether it is one of the gym's is for the service to say.
    private static void CheckRemovals(GymMapDocument map)
    {
        var removed = map.Removed ?? [];
        var ids = removed.Select(r => r.SectionId).ToHashSet();
        var drawn = map.Floors.SelectMany(f => f.Sections).Select(s => s.Id);
        Require(removed.Count <= MaxSections, SectionCountMessage);
        Require(ids.Count == removed.Count, SameSectionMessage);
        Require(!ids.Contains(Guid.Empty) && !drawn.Any(ids.Contains), GymMapService.SectionMessage);
        Require(!removed.Any(r => r.MoveTo is { } to && ids.Contains(to)), RemovedTargetMessage);
    }

    private static void CheckFloor(GymMapFloor floor)
    {
        Require(floor.Name.Length is >= 1 and <= FloorNameMaxLength, FloorNameMessage);
        ProhibitedWordList.EnsureAllowed(floor.Name);
        Require(floor.Width is >= MinSize and <= MaxSize && floor.Height is >= MinSize and <= MaxSize, SizeMessage);
        Require(floor.Walls.Count <= MaxWallLinesPerFloor, WallLineCountMessage);
        Require(floor.Labels.Count <= MaxLabelsPerFloor, LabelCountMessage);
        foreach (var shape in Shapes(floor))
        {
            Require(shape.Count <= MaxPointsPerShape, ShapePointsMessage);
            Require(shape.All(p => IsInside(floor, p.X, p.Y)), OutsideMessage);
        }

        foreach (var line in floor.Walls)
        {
            Require(line.Points.Count >= 2, TooFewPointsMessage);
            Require(!GymMapShape.Repeats(line.Points, closed: false), SamePointMessage);
        }

        foreach (var closed in floor.Sections.Select(s => s.Points).Append(floor.Outline).OfType<IReadOnlyList<GymMapPoint>>())
        {
            Require(closed.Count >= 3, TooFewPointsMessage);
            Require(!GymMapShape.Repeats(closed, closed: true), SamePointMessage);
            Require(!GymMapCrossing.Crosses(closed), CrossingMessage);
            Require(GymMapShape.Area(closed) > MinArea, NoRoomMessage);
        }

        GymMapLayerRules.Check(floor);
        CheckTexts(floor);
    }

    private static void CheckTexts(GymMapFloor floor)
    {
        foreach (var label in floor.Labels)
        {
            Require(label.Text.Length is >= 1 and <= LabelMaxLength, LabelTextMessage);
            Require(IsInside(floor, label.X, label.Y), OutsideMessage);
            ProhibitedWordList.EnsureAllowed(label.Text);
        }

        foreach (var name in floor.Sections.Select(s => s.Name).OfType<string>())
        {
            GymSectionService.Validate(name);
        }
    }

    private static IEnumerable<IReadOnlyList<GymMapPoint>> Shapes(GymMapFloor floor) =>
        floor.Walls.Select(l => l.Points)
            .Concat(floor.Sections.Select(s => s.Points).Append(floor.Outline).OfType<IReadOnlyList<GymMapPoint>>())
            .Concat(GymMapLayerRules.Areas(floor).Select(a => a.Points));
}
