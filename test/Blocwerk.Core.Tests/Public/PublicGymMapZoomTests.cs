// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;
using Blocwerk.Core.Gyms.Map;
using Blocwerk.Core.Tests.Gyms;
using Blocwerk.Web.Components.Pages.Public;

namespace Blocwerk.Core.Tests.Public;

/// <summary>What a script needs to zoom and pan a visitor's drawing of a floor, which without it looks as before.</summary>
public sealed class PublicGymMapZoomTests
{
    private static readonly Guid Cave = Guid.NewGuid();
    private static readonly Guid Slab = Guid.NewGuid();

    [Fact]
    public async Task TheWholeFloor_StartsAndEndsOnItsOwnBox_AndKeepsItsWordsTheirSize()
    {
        var html = await DrawAsync(crop: false);

        Assert.Contains("data-view=\"-0.5 -0.5 61 41\"", html, StringComparison.Ordinal);
        Assert.Contains("data-whole=\"-0.5 -0.5 61 41\"", html, StringComparison.Ordinal);
        Assert.Contains("class=\"gym-plan-whole\"", html, StringComparison.Ordinal);
        Assert.Contains("data-at=\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("gym-plan-beyond", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ASectionsName_StandsInAPill_WithItsBouldersUnder_AndNoAgeInWords()
    {
        var html = await DrawAsync(crop: false);

        Assert.Equal(2, html.Split("class=\"gym-plan-pill\"").Length - 1);
        Assert.Equal(2, html.Split("class=\"gym-plan-count\"").Length - 1);
        Assert.DoesNotContain(" old", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ASectionsPiece_HasTheWholeFloorBehindItsButton_AndWordsForBothViews()
    {
        var html = await DrawAsync(crop: true);

        Assert.Contains("data-whole=\"-0.5 -0.5 61 41\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("data-view=\"-0.5 -0.5 61 41\"", html, StringComparison.Ordinal);
        Assert.Contains("gym-plan-close", html, StringComparison.Ordinal);
        Assert.Contains("gym-plan-pills gym-plan-beyond", html, StringComparison.Ordinal);
        Assert.Contains("data-ref=\"whole\"", html, StringComparison.Ordinal);
    }

    private static async Task<string> DrawAsync(bool crop)
    {
        using var h = new WallTestHarness();
        var floor = GymMapKit.Floor(new GymMapSection(Cave, null, GymMapKit.Square(2, 2, 20)), new GymMapSection(Slab, null, GymMapKit.Square(15, 2, 20))) with
        {
            Width = 60,
            Height = 40,
            Outline = [new(0, 0), new(60, 0), new(60, 40), new(0, 40)],
        };
        var parameters = new Dictionary<string, object?>
        {
            [nameof(PublicGymMap.GymId)] = Guid.NewGuid(),
            [nameof(PublicGymMap.Map)] = new GymMapDocument([floor]),
            [nameof(PublicGymMap.Sections)] = new[] { new GymSectionCard(Cave, "Cave", 1, null, []), new GymSectionCard(Slab, "Slab", 1, null, []) },
            [nameof(PublicGymMap.Page)] = "/public/gyms",
            [nameof(PublicGymMap.Crop)] = crop,
            [nameof(PublicGymMap.Marked)] = crop ? Cave : null,
        };
        return (await GymPageKit.RenderAsync<PublicGymMap>(h, null, "public/gyms", parameters)).Html;
    }
}
