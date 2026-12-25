// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;
using Blocwerk.Core.Gyms.Map;
using Blocwerk.Core.Moderation;
using Blocwerk.Core.Services;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>Each rule of a map once at its limit and once beyond it.</summary>
public sealed class GymMapRulesTests
{
    private static readonly Dictionary<string, (Func<int, GymMapDocument> Make, int Fits, int Breaks, string Message)> Limits = new()
    {
        ["floors"] = (n => new([.. Many(n, i => Bare("F" + i))]), 20, 21, GymMapRules.FloorCountMessage),
        ["no floor"] = (n => new([.. Many(n, i => Bare("F" + i))]), 1, 0, GymMapRules.FloorCountMessage),
        ["floor name"] = (n => One(Bare(new string('a', n))), 40, 41, GymMapRules.FloorNameMessage),
        ["no floor name"] = (n => One(Bare(new string('a', n) + "  ")), 1, 0, GymMapRules.FloorNameMessage),
        ["width"] = (n => One(Bare() with { Width = n }), 500, 501, GymMapRules.SizeMessage),
        ["height"] = (n => One(Bare() with { Height = n }), 1, 0, GymMapRules.SizeMessage),
        ["points in a shape"] = (n => One(Bare() with { Walls = [Line(n)] }), 200, 201, GymMapRules.ShapePointsMessage),
        ["points in all"] = (n => One(Bare() with { Walls = [.. Many(15, _ => Line(200)), .. Many(n > 3000 ? 1 : 0, _ => Line(n - 3000))] }), 3000, 3002, GymMapRules.PointsMessage),
        ["outline points"] = (n => One(Bare() with { Outline = GymMapKit.Square()[..n] }), 3, 2, GymMapRules.TooFewPointsMessage),
        ["section points"] = (n => One(Bare() with { Sections = [new(Guid.NewGuid(), null, GymMapKit.Square()[..n])] }), 3, 2, GymMapRules.TooFewPointsMessage),
        ["line points"] = (n => One(Bare() with { Walls = [Line(n)] }), 2, 1, GymMapRules.TooFewPointsMessage),
        ["sections"] = (n => new([Sections("A", n / 2), Sections("B", n - (n / 2))]), 200, 201, GymMapRules.SectionCountMessage),
        ["wall lines"] = (n => One(Bare() with { Walls = [.. Many(n, _ => Line(2))] }), 100, 101, GymMapRules.WallLineCountMessage),
        ["labels"] = (n => One(Bare() with { Labels = [.. Many(n, _ => Label("Bar"))] }), 100, 101, GymMapRules.LabelCountMessage),
        ["label text"] = (n => One(Bare() with { Labels = [Label(new string('a', n))] }), 40, 41, GymMapRules.LabelTextMessage),
        ["new name"] = (n => One(Bare() with { Sections = [new(Guid.NewGuid(), new string('a', n), null)] }), 64, 65, GymSectionService.NameMessage),
        ["inside"] = (n => One(Bare() with { Walls = [new(Guid.NewGuid(), [new(0, 0), new(n, 20)])] }), 20, 21, GymMapRules.OutsideMessage),
        ["inside, below"] = (n => One(Bare() with { Labels = [new(Guid.NewGuid(), "Bar", 1, n)] }), 0, -1, GymMapRules.OutsideMessage),
        ["size in bytes"] = (n => new([.. Many(n, i => Bare("F" + i) with { Labels = [.. Many(100, _ => Label(new string('ä', 20)))] })]), 12, 20, GymMapRules.TooBigMessage),
    };

    public static TheoryData<string> Names => new(Limits.Keys);

    [Theory]
    [MemberData(nameof(Names))]
    public void ARule_HoldsAtItsLimit_AndRefusesBeyondIt(string rule)
    {
        var (make, fits, breaks, message) = Limits[rule];

        GymMapRules.Check(make(fits));

        Assert.Equal(message, Assert.Throws<UserFacingException>(() => GymMapRules.Check(make(breaks))).Message);
    }

    [Fact]
    public void ACornerOnTheEdgeOfAnUnevenFloor_IsInsideIt()
    {
        var floor = Bare() with { Width = 9.9996, Height = 7.0006, Outline = [new(0, 0), new(9.9996, 0), new(9.9996, 7.0006)] };

        var stored = GymMapRules.Check(One(floor)).Floors[0];

        Assert.Equal((10, 7.001, new GymMapPoint(10, 7.001)), (stored.Width, stored.Height, stored.Outline![2]));
    }

    [Theory]
    [InlineData("0,0 4,0 0,0", GymMapRules.SamePointMessage)]
    [InlineData("0,0 4,0 4,0", GymMapRules.SamePointMessage)]
    [InlineData("1,1 1.0001,1 5,1 5,5", GymMapRules.SamePointMessage)]
    [InlineData("0,0 2,2 4,4", GymMapRules.NoRoomMessage)]
    [InlineData("0,0 1,0 0,0.02", GymMapRules.NoRoomMessage)]
    public void AShapeWithPointsInOnePlace_OrNoRoomInside_IsRefused(string corners, string message)
    {
        GymMapPoint[] shape = [.. corners.Split(' ').Select(c => c.Split(',')).Select(c => new GymMapPoint(Number(c[0]), Number(c[1])))];

        Refused(message, One(Bare() with { Outline = shape }));
        Refused(message, One(Bare() with { Sections = [new(Guid.NewGuid(), null, shape)] }));
    }

    [Fact]
    public void AWallLine_MayComeBack_ButNotStandStill()
    {
        GymMapRules.Check(One(Bare() with { Walls = [new(Guid.NewGuid(), [new(0, 0), new(4, 0), new(0, 0)])] }));
        Refused(GymMapRules.SamePointMessage, One(Bare() with { Walls = [new(Guid.NewGuid(), [new(1, 1), new(1.0001, 1)])] }));
    }

    private static double Number(string text) => double.Parse(text, System.Globalization.CultureInfo.InvariantCulture);

    [Fact]
    public void IdsNamesAndShapes_AreChecked()
    {
        var floor = Bare();
        var id = Guid.NewGuid();
        var section = GymMapKit.Section(id);
        Refused(GymMapRules.SameFloorNameMessage, new([floor, Bare("ground FLOOR")]));
        Refused(GymMapRules.SameIdMessage, new([floor, floor with { Name = "Upstairs" }]));
        Refused(GymMapRules.SameIdMessage, One(floor with { Labels = [new(floor.Id, "Bar", 1, 1)] }));
        Refused(GymMapRules.SameSectionMessage, new([floor with { Sections = [section] }, Bare("Upstairs") with { Sections = [section] }]));
        GymMapPoint[] bowtie = [new(0, 0), new(4, 4), new(4, 0), new(0, 4)];
        Refused(GymMapRules.CrossingMessage, One(floor with { Outline = bowtie }));
        Refused(GymMapRules.CrossingMessage, One(floor with { Sections = [new(id, null, bowtie)] }));

        // Two triangles that touch at one shared corner.
        GymMapRules.Check(One(floor with { Outline = [new(0, 0), new(4, 0), new(2, 2), new(4, 4), new(0, 4), new(2, 2)] }));
        Refused(GymMapRules.OutsideMessage, One(floor with { Outline = [new(double.NaN, 0), new(4, 0), new(4, 4)] }));
        Refused(ProhibitedWordList.Message, One(floor with { Name = "slut" }));
        Refused(ProhibitedWordList.Message, One(floor with { Labels = [Label("slut")] }));
        Refused(ProhibitedWordList.Message, One(floor with { Sections = [new(id, "slut", null)] }));
    }

    [Fact]
    public void TextsAreTrimmed_AndPointsRounded()
    {
        var map = GymMapRules.Check(One(Bare("  Upstairs ") with
        {
            Sections = [new(Guid.NewGuid(), " Cave ", [new(1.23456, 1), new(2, 1), new(2, 2)])],
            Labels = [new(Guid.NewGuid(), " Bar ", 1.00049, 2)],
        }));

        var floor = Assert.Single(map.Floors);
        Assert.Equal(("Upstairs", "Cave", 1.235, "Bar", 1.0), (floor.Name, floor.Sections[0].Name, floor.Sections[0].Points![0].X, floor.Labels[0].Text, floor.Labels[0].X));
    }

    [Fact]
    public void Changes_SayWhatDiffers_AndTheSummaryNamesThree()
    {
        var (kept, gone, moved) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var names = new Dictionary<Guid, string> { [kept] = "Cave", [gone] = "Slab", [moved] = "Roof" };
        var floor = Bare() with { Sections = [GymMapKit.Section(kept), GymMapKit.Section(gone), GymMapKit.Section(moved)] };
        var after = One(floor with
        {
            Outline = GymMapKit.Square(),
            Sections = [GymMapKit.Section(kept, "Big cave"), GymMapKit.Section(moved, x: 5), new(Guid.NewGuid(), "Arch", null)],
        });

        var changes = GymMapChanges.Between(One(floor), after, names);

        Assert.Equal(
            [
                new(GymMapChangeKind.Renamed, "Cave", "is now “Big cave”"),
                new(GymMapChangeKind.Moved, "Roof", "has another shape or place"),
                new(GymMapChangeKind.Added, "Arch", "Ground floor"),
                new(GymMapChangeKind.Removed, "Slab", "only off the map, its boulders stay"),
                new(GymMapChangeKind.Moved, "Outline", "Ground floor"),
            ],
            changes);
        Assert.Equal("Cave, Roof, Arch and 2 more", GymMapChanges.Summary(changes));
        Assert.Empty(GymMapChanges.Between(after, after, names));
        Assert.Equal(256, GymMapChanges.Summary([new(GymMapChangeKind.Added, new string('a', 300), null)]).Length);
    }

    private static void Refused(string message, GymMapDocument map) =>
        Assert.Equal(message, Assert.Throws<UserFacingException>(() => GymMapRules.Check(map)).Message);

    private static IEnumerable<T> Many<T>(int count, Func<int, T> make) => Enumerable.Range(0, count).Select(make);

    private static GymMapDocument One(GymMapFloor floor) => new([floor]);

    private static GymMapFloor Bare(string name = "Ground floor") => new(Guid.NewGuid(), name, 20, 20, null, [], [], []);

    private static GymMapFloor Sections(string name, int count) =>
        Bare(name) with { Sections = [.. Many(count, _ => new GymMapSection(Guid.NewGuid(), null, null))] };

    private static GymMapLine Line(int points) => new(Guid.NewGuid(), [.. Many(points, i => new GymMapPoint(i % 20, 1))]);

    private static GymMapLabel Label(string text) => new(Guid.NewGuid(), text, 1, 1);
}
