// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;
using Blocwerk.Core.Gyms.Map;
using Blocwerk.Core.Tests.Gyms;
using Blocwerk.Web.Components.Pages.Public;

namespace Blocwerk.Core.Tests.Public;

/// <summary>Mats, climbing walls, stairs and wall thickness in the visitors' drawing of a floor.</summary>
public sealed class PublicGymMapLayersTests
{
    private static readonly Guid Cave = Guid.NewGuid();

    [Fact]
    public async Task EachPart_IsDrawn_InTheOrderOfTheScripts()
    {
        var floor = Bare() with
        {
            Mats = [new(Guid.NewGuid(), GymMapKit.Square(side: 9))],
            Climbing = [new(Guid.NewGuid(), [new(1, 1), new(5.5, 1), new(1, 3)])],
            Stairs = [new(Guid.NewGuid(), 15, 14.5, 2, 1.8, 45)],
            Walls = [new(Guid.NewGuid(), [new(1, 19), new(9, 19)], GymMapThickness.Thick), new(Guid.NewGuid(), [new(1, 18), new(9, 18)])],
        };

        var html = await DrawAsync(floor);

        string[] order =
            ["gym-plan-ground", "gym-plan-mats", "gym-plan-section", "gym-plan-climbing", "gym-plan-stairs", "gym-plan-outline", "gym-plan-wall thick", "gym-plan-name"];
        var places = order.Select(part => html.IndexOf(part, StringComparison.Ordinal)).ToList();
        Assert.DoesNotContain(-1, places);
        Assert.Equal(places.Order(), places);
        Assert.Contains("points=\"1,1 5.5,1 1,3\"", html, StringComparison.Ordinal);
        Assert.Contains("translate(15 14.5) rotate(45)", html, StringComparison.Ordinal);
        Assert.Equal(2, html.Split("<line ").Length - 1);
    }

    [Fact]
    public async Task LongStairs_HaveAtMostSixtySteps()
    {
        var html = await DrawAsync(Bare() with { Width = 500, Height = 500, Stairs = [new(Guid.NewGuid(), 250, 250, 2, 500, 0)] });

        Assert.Equal(59, html.Split("<line ").Length - 1);
    }

    [Fact]
    public async Task AMapWithoutThem_HasNone()
    {
        var html = await DrawAsync(Bare());

        Assert.Contains("gym-plan-section", html, StringComparison.Ordinal);
        Assert.All(["gym-plan-mats", "gym-plan-climbing", "gym-plan-stairs"], part => Assert.DoesNotContain(part, html, StringComparison.Ordinal));
    }

    private static GymMapFloor Bare() => GymMapKit.Floor(GymMapKit.Section(Cave)) with { Outline = [new(0, 0), new(20, 0), new(20, 20), new(0, 20)] };

    private static async Task<string> DrawAsync(GymMapFloor floor)
    {
        using var h = new WallTestHarness();
        var parameters = new Dictionary<string, object?>
        {
            [nameof(PublicGymMap.GymId)] = Guid.NewGuid(),
            [nameof(PublicGymMap.Map)] = new GymMapDocument([floor]),
            [nameof(PublicGymMap.Sections)] = new[] { new GymSectionCard(Cave, "Cave", 1, null, []) },
            [nameof(PublicGymMap.Page)] = "/public/gyms",
        };
        return (await GymPageKit.RenderAsync<PublicGymMap>(h, null, "public/gyms", parameters)).Html;
    }
}
