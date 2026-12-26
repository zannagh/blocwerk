// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms.Map;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>Climbing walls, mats, stairs and wall thickness from the draft to a version and back.</summary>
public sealed class GymMapLayerTests
{
    [Fact]
    public void AnOldMap_IsWrittenAsItWas()
    {
        const string Old = """{"floors":[{"id":"11111111-1111-1111-1111-111111111111","name":"Ground floor","width":20,"height":20,"walls":[{"id":"22222222-2222-2222-2222-222222222222","points":[{"x":1,"y":1},{"x":2,"y":1}]}],"sections":[],"labels":[]}]}""";

        Assert.Equal(Old, GymMapJson.Write(GymMapRules.Check(GymMapJson.Read(Old))));
    }

    [Fact]
    public void AMapWithAllParts_ComesBackFromItsJson()
    {
        var map = GymMapRules.Check(new([Full()]));
        var json = GymMapJson.Write(map);

        Assert.Equal(json, GymMapJson.Write(GymMapRules.Check(GymMapJson.Read(json))));
        Assert.Contains("\"thickness\":\"thick\"", json, StringComparison.Ordinal);
        var floor = GymMapJson.Read(json).Floors[0];
        Assert.Equal((1, 1, 1, GymMapThickness.Thick), (floor.Climbing!.Count, floor.Mats!.Count, floor.Stairs!.Count, floor.Walls[0].Thickness));
    }

    [Fact]
    public void EmptyListsAndANormalThickness_AreLeftOut()
    {
        var floor = Full() with { Climbing = [], Mats = [], Stairs = [] };
        floor = floor with { Walls = [floor.Walls[0] with { Thickness = GymMapThickness.Normal }] };

        var stored = GymMapRules.Check(new([floor])).Floors[0];

        Assert.Equal((null, null, null, null), (stored.Climbing, stored.Mats, stored.Stairs, stored.Walls[0].Thickness));
    }

    [Fact]
    public void TheChanges_NameTheNewParts()
    {
        var full = Full();
        var bare = full with { Climbing = null, Mats = null, Stairs = null };
        var names = new Dictionary<Guid, string>();

        var changes = GymMapChanges.Between(new([bare]), new([full]), names);

        Assert.Equal(["Climbing walls", "Mats", "Stairs"], changes.Select(c => c.What));
        Assert.All(changes, c => Assert.Equal((GymMapChangeKind.Moved, "Ground floor"), (c.Kind, c.More)));
        Assert.Empty(GymMapChanges.Between(new([bare]), new([bare with { Climbing = [], Mats = [], Stairs = [] }]), names));
    }

    [Fact]
    public async Task PublishingAndGoingBack_KeepTheNewParts()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var floor = Full() with { Sections = [GymMapKit.Section(w.SectionId)] };
        await GymMapKit.PublishAsync(h, w.Owner, w.GymId, new([floor]));
        await GymMapKit.PublishAsync(h, w.Owner, w.GymId, new([floor with { Climbing = null, Mats = null, Stairs = null }]));
        var maps = GymMapKit.MapsAs(h, w.Owner);

        await maps.RestoreAsync(w.GymId, 1, (await maps.DraftAsync(w.GymId)).Revision);

        var parts = Parts(floor);
        Assert.Equal(parts, Parts((await maps.DraftAsync(w.GymId)).Document.Floors[0]));
        var version = (await maps.VersionAsync(w.GymId, 1))!;
        Assert.Equal((parts, parts), (Parts(version.Document.Floors[0]), Parts(version.Shown.Floors[0])));
        await maps.PublishAsync(w.GymId, (await maps.DraftAsync(w.GymId)).Revision);
        Assert.Equal(parts, Parts((await maps.PublishedAsync(w.GymId))!.Floors[0]));
    }

    private static string Parts(GymMapFloor floor) => GymMapJson.Write(new { floor.Walls, floor.Climbing, floor.Mats, floor.Stairs });

    private static GymMapFloor Full() => GymMapKit.Floor() with
    {
        Walls = [new(Guid.NewGuid(), [new(1, 1), new(5, 1)], GymMapThickness.Thick)],
        Climbing = [new(Guid.NewGuid(), GymMapKit.Square())],
        Mats = [new(Guid.NewGuid(), GymMapKit.Square(6))],
        Stairs = [new(Guid.NewGuid(), 12, 12, 2, 4, 45)],
    };
}
