// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;

namespace Blocwerk.Core.Tests.EditorCopies;

/// <summary>The wall every copy shows: one hold of each kind the editor treats differently, with fixed ids.</summary>
internal static class EditorWall
{
    public static readonly Guid WallId = Id(0xA0);
    public static readonly Guid Panel = Id(0xC0);
    public static readonly Guid NextPanel = Id(0xC1);
    public static readonly Guid Circle = Id(1);
    public static readonly Guid Foot = Id(2);
    public static readonly Guid Outline = Id(3);
    public static readonly Guid Pocket = Id(4);
    public static readonly Guid Virtual = Id(5);
    public static readonly Guid SecondVirtual = Id(6);
    public static readonly Guid Kept = Id(7);
    public static readonly Guid Stacked = Id(8);
    public static readonly Guid Plain = Id(9);
    public static readonly Guid Changed = Id(10);
    public static readonly Guid New = Id(11);
    public static readonly Guid Pinch = Id(12);

    /// <summary>The holds, made anew for every copy: the editor changes them in place.</summary>
    public static List<Hold> Holds() =>
    [
        On(Circle, 0.12, 0.23, "red", h => (h.Name, h.HandType, h.Material) = ("Start", HoldHandType.Jug, HoldMaterial.PU)),
        On(Foot, 0.3, 0.7, "yellow", h => h.Category = HoldCategory.Foot),
        On(Outline, 0.45, 0.35, "blue", h => (h.ShapePoints, h.ProposedColor) = (Octagon(0.03), "blue")),
        On(Pocket, 0.6, 0.5, "green", h => (h.ShapePoints, h.ShapeHoles) = (Octagon(0.04), [Octagon(0.012)])),
        On(Virtual, 0.8, 0.1, "purple", h => h.IsVirtual = true),
        On(SecondVirtual, 0.82, 0.12, "purple", h => h.IsVirtual = true),
        On(Kept, 0.7, 0.8, "orange", h => h.KeptUnconfirmedGeneration = 2),
        On(Stacked, 0.605, 0.505, "white", h => h.StackedOnHoldId = Pocket),
        On(Plain, 0.9, 0.9, null, _ => { }),
        On(Changed, 0.2, 0.55, "black", h => h.NeedsReview = true),
        On(New, 0.75, 0.6, "wood-medium", h => h.Material = HoldMaterial.Wood),
        On(Pinch, 0.35, 0.15, "pink", Pull),
    ];

    /// <summary>The holds that were there before the last update: all but <see cref="New"/>.</summary>
    public static HashSet<Guid> Carried() => [.. Holds().Select(h => h.Id).Where(id => id != New)];

    /// <summary>The wall's border.</summary>
    public static List<ShapePoint> Border() =>
        [Point(0.05, 0.05), Point(0.95, 0.06), Point(0.94, 0.95), Point(0.06, 0.94)];

    /// <summary>Which boulders use which hold: one in use, one in use twice, one only by a boulder of an old wall.</summary>
    public static Task<Dictionary<Guid, List<HoldUsageRef>>> UsageAsync() => Task.FromResult(new Dictionary<Guid, List<HoldUsageRef>>
    {
        [Circle] = [Use(0xB1, "Morning Light", "6B", HoldType.Start), Use(0xB2, "Side Door", null, HoldType.Normal, draft: true)],
        [Pocket] = [Use(0xB1, "Morning Light", "6B", HoldType.Top)],
        [Foot] = [Use(0xB3, "Old Friend", "5+", HoldType.Normal, historic: true)],
    });

    /// <summary>The holds as the steps of a wall update show them.</summary>
    public static List<PanelHold> PanelHolds(int offset = 0) =>
        [.. Holds().Take(5).Select(h => new PanelHold(offset == 0 ? h.Id : Id(offset + h.Id.ToByteArray()[15]), h.X, h.Y, h.Radius, h.Color, h.Category, h.ShapePoints, h.IsVirtual, h.ShapeHoles))];

    /// <summary>A fixed id.</summary>
    public static Guid Id(int n) => Guid.Parse($"00000000-0000-0000-0000-{n:x12}");

    /// <summary>An irregular octagon.</summary>
    public static List<ShapePoint> Octagon(double radius) =>
        [.. ShapePoint.DefaultOctagon(radius).Select((p, i) => Point(p.Dx * (1 + (0.07 * (i % 3))), p.Dy * (1 - (0.05 * (i % 2)))))];

    private static ShapePoint Point(double x, double y) => new() { Dx = x, Dy = y };

    private static HoldUsageRef Use(int boulder, string name, string? grade, HoldType type, bool draft = false, bool historic = false) =>
        new(Id(boulder), name, grade, type, default, draft, historic);

    private static void Pull(Hold hold)
    {
        hold.SetPull(Point(0, 0.05));
        hold.SetSqueeze(Point(0.04, 0));
    }

    private static Hold On(Guid id, double x, double y, string? color, Action<Hold> more)
    {
        var hold = new Hold { Id = id, WallId = WallId, WallPanelId = Panel, X = x, Y = y, Radius = 0.021, Color = color, Generation = 2 };
        more(hold);
        return hold;
    }
}
