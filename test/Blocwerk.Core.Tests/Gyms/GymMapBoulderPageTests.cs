// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Gyms.Map;
using Blocwerk.Web.Components.Pages.Gyms;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using GymPage = Blocwerk.Web.Components.Pages.Gyms.GymPage;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>The boulders on a gym's map: their dots and the filter.</summary>
public sealed class GymMapBoulderPageTests
{
    private const string Filtered = "?color=red&from=6A&to=6C";

    [Fact]
    public async Task AFilterOfTheAddress_Counts_AndSaysItself()
    {
        using var h = new WallTestHarness();
        var m = await WorldAsync(h);

        var html = (await RenderAsync(h, m, Filtered)).Html;

        Assert.Contains("<b aria-hidden=\"true\">1</b><span class=\"visually-hidden\">, 1 match</span>", html, StringComparison.Ordinal);
        Assert.Matches("<h2[^>]*>1 boulder matches</h2>", html);
        Assert.Contains("Red · 6A to 6C", System.Net.WebUtility.HtmlDecode(html), StringComparison.Ordinal);
        Assert.Contains("1 of 3 boulders", html, StringComparison.Ordinal);
        Assert.DoesNotContain("0 of 1 boulder", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnOpenSection_ListsItsMatches_AndOffersAll()
    {
        using var h = new WallTestHarness();
        var m = await WorldAsync(h);

        var html = (await RenderAsync(h, m, $"{Filtered}&section={m.Slab}")).Html;

        Assert.Contains("Easy red", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Hard red", html, StringComparison.Ordinal);
        Assert.DoesNotContain("Easy blue", html, StringComparison.Ordinal);
        Assert.Contains(">Show all 3</button>", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WhatIsNotOffered_IsIgnored_AndAMapThatCannotReadItsBoulders_HasNoFilter()
    {
        using var h = new WallTestHarness();
        var m = await WorldAsync(h);
        var failing = Substitute.For<ISectionBoulderService>();
        var cards = await SectionBoulderServiceTests.BouldersAs(h, m.World.Owner).SectionsAsync(m.World.GymId);
        failing.SectionsAsync(default).ReturnsForAnyArgs(cards);
        failing.OnMapAsync(default).ThrowsAsyncForAnyArgs(new InvalidOperationException("broken"));

        var plain = (await RenderAsync(h, m)).Html;
        var unknown = (await RenderAsync(h, m, "?color=mauve&from=9C&to=x")).Html;
        var broken = (await RenderAsync(h, m, Filtered, failing)).Html;

        Assert.Contains("gym-map-filter", plain, StringComparison.Ordinal);
        Assert.Equal(plain, unknown);
        Assert.Contains("gym-map-stage", broken, StringComparison.Ordinal);
        Assert.DoesNotContain("gym-map-filter", broken, StringComparison.Ordinal);
    }

    [Fact]
    public async Task ADot_IsOnlyForAPlaceInsideItsSection_AndAMatch()
    {
        using var h = new WallTestHarness();
        var m = await WorldAsync(h);

        await RenderAsync(h, m, whileOpen: kit =>
        {
            var part = kit.The<GymMapPart>();
            var ground = m.Map.Floors[0];
            Assert.Equal(["6A", "6C"], part.Dots(ground).Select(d => d.Grade!).Order());

            part.Narrow(new GymMapFilter(["blue"]));

            Assert.Equal("6C", Assert.Single(part.Dots(ground)).Grade);
            return Task.CompletedTask;
        });
    }

    [Fact]
    public async Task AStyleOfTheAddress_Counts_GroupsTheOpenSection_AndPalesWhatOnlyClimbersSay()
    {
        using var h = new WallTestHarness();
        var m = await WorldAsync(h);
        await DynamicAsync(h, m);

        var html = (await RenderAsync(h, m, "?like=dynamic")).Html;
        var open = (await RenderAsync(h, m, $"?like=dynamic&section={m.Slab}", whileOpen: kit =>
        {
            Assert.Equal([false, true], kit.The<GymMapPart>().Dots(m.Map.Floors[0]).OrderBy(d => d.Grade).Select(d => d.Pale));
            return Task.CompletedTask;
        })).Html;
        var filter = string.Empty;
        await RenderAsync(h, m, "?like=dynamic", whileOpen: async kit =>
        {
            await kit.TapAsync<GymMapPart>(part =>
            {
                part.ToggleFiltering();
                return Task.CompletedTask;
            });
            filter = kit.HtmlNow();
        });
        var plain = (await RenderAsync(h, m)).Html;
        var unknown = (await RenderAsync(h, m, "?like=funky")).Html;

        Assert.Matches("<h2[^>]*>2 boulders match</h2>", html);
        Assert.Contains("2 of 3 boulders", html, StringComparison.Ordinal);
        Assert.Contains("The gym says dynamic", open, StringComparison.Ordinal);
        Assert.Contains("Climbers say dynamic", open, StringComparison.Ordinal);
        Assert.Contains("Pale dots are what climbers say.", filter, StringComparison.Ordinal);
        Assert.Contains("1 climber<", open, StringComparison.Ordinal);
        Assert.Equal(plain, unknown);
    }

    // The gym calls "Easy red" dynamic, one climber says so of "Easy blue".
    private static async Task DynamicAsync(WallTestHarness h, (SectionWorld World, Guid Slab, GymMapDocument Map) m)
    {
        Guid blue;
        await using (var db = h.CreateContext())
        {
            var boulders = db.Boulders.IgnoreQueryFilters().Where(b => b.WallId == m.Slab);
            await boulders.Where(b => b.Name == "Easy red").ExecuteUpdateAsync(s => s.SetProperty(b => b.Styles, BoulderStyle.Dynamic));
            blue = (await boulders.SingleAsync(b => b.Name == "Easy blue")).Id;
        }

        await StyleKit.VoterAsync(h, m.World with { BoulderId = blue }, "voter", BoulderStyle.Dynamic);
    }

    // Slab, from 8 to 12 across: a red 6A and a blue 6C inside it, a red 7A placed beside it. The Cave keeps its one without a colour.
    private static async Task<(SectionWorld World, Guid Slab, GymMapDocument Map)> WorldAsync(WallTestHarness h)
    {
        var w = await SectionKit.WorldAsync(h);
        var slab = (await SectionKit.SectionsAs(h, w.Owner).AddAsync(w.GymId, "Slab")).Id;
        var boulders = SectionBoulderServiceTests.BouldersAs(h, w.Moderator);
        foreach (var (name, grade, color, x) in new[] { ("Easy red", "6A", "red", 9.0), ("Easy blue", "6C", "blue", 10.0), ("Hard red", "7A", "red", 2.0) })
        {
            var added = await boulders.AddAsync(slab, new SectionBoulderInput(grade, color, name));
            await using var db = h.CreateContext();
            await db.Boulders.IgnoreQueryFilters().Where(b => b.Id == added.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(b => b.PlanX, x).SetProperty(b => b.PlanY, 2.0));
        }

        return (w, slab, new GymMapDocument([GymMapKit.Floor(GymMapKit.Section(w.SectionId), GymMapKit.Section(slab, x: 8)), GymMapKit.Floor()]));
    }

    private static Task<GymPageKit> RenderAsync(
        WallTestHarness h, (SectionWorld World, Guid Slab, GymMapDocument Map) m, string query = "", ISectionBoulderService? boulders = null,
        Func<GymPageKit, Task>? whileOpen = null)
    {
        var maps = Substitute.For<IGymMapService>();
        maps.PublishedAsync(default).ReturnsForAnyArgs(m.Map);
        return GymPageKit.RenderAsync<GymPage>(
            h, m.World.Owner, $"gyms/{m.World.GymId}{query}", new() { [nameof(GymPage.GymId)] = m.World.GymId },
            maps: maps, boulders: boulders, whileOpen: whileOpen);
    }
}
