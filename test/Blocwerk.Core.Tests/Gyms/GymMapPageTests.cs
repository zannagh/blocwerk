// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.RegularExpressions;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Gyms.Map;
using Blocwerk.Web.Components.Pages.Gyms;
using Blocwerk.Web.Components.Pages.Sessions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using GymPage = Blocwerk.Web.Components.Pages.Gyms.GymPage;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>A gym's page with and without a published map.</summary>
public sealed class GymMapPageTests
{
    private const string List = "<div class=\"gym-list-all\"";

    [Fact]
    public async Task WithoutAMap_ThePageIsTheSame_AsWithAServiceThatFails()
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        var failing = Substitute.For<IGymMapService>();
        failing.PublishedAsync(default).ThrowsAsyncForAnyArgs(new InvalidOperationException("broken"));
        var empty = new GymMapDocument([GymMapKit.Floor()]);

        var none = (await RenderAsync(h, w.Owner, w.GymId, Maps(null))).Html;
        var broken = (await RenderAsync(h, w.Owner, w.GymId, failing)).Html;
        var undrawn = (await RenderAsync(h, w.Owner, w.GymId, Maps(empty))).Html;

        Assert.DoesNotContain("gym-map-stage", none, StringComparison.Ordinal);
        Assert.DoesNotContain(">Map</button>", none, StringComparison.Ordinal);
        Assert.Contains("Cave", none, StringComparison.Ordinal);
        Assert.Equal(none, broken);
        Assert.Equal(none, undrawn);
    }

    [Fact]
    public async Task AGymWithoutSections_DoesNotAskForItsMap()
    {
        using var h = new WallTestHarness();
        var (gymId, owner) = await GymKit.GymAsync(h);
        var maps = Maps(null);

        await RenderAsync(h, owner, gymId, maps);

        await maps.DidNotReceiveWithAnyArgs().PublishedAsync(default);
    }

    [Fact]
    public async Task WithAMap_ItShowsTheFloors_TheCounts_AndWhatIsNotOnIt()
    {
        using var h = new WallTestHarness();
        var m = await WorldAsync(h);

        var html = (await RenderAsync(h, m.World.Owner, m.World.GymId, m.Maps)).Html;

        Assert.Contains("title=\"Ground floor\"", html, StringComparison.Ordinal);
        Assert.Contains("title=\"Attic\"", html, StringComparison.Ordinal);
        Assert.Matches("<h2[^>]*>3 sections</h2>", html);
        Assert.Matches("<h3[^>]*>Ground floor</h3>", html);
        Assert.Matches(">Info</button>.*>Map</button>.*>Sections</button>", html.ReplaceLineEndings(" "));
        Assert.InRange(html.IndexOf("Not on the map", StringComparison.Ordinal), html.IndexOf(">Cave<", StringComparison.Ordinal), html.IndexOf(">Barn<", StringComparison.Ordinal));
        Assert.DoesNotContain("has no map yet", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AMapWithoutSections_SaysWhatToDo_UnlessNothingCanBeLogged(bool hidden)
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        if (hidden)
        {
            await GymKit.HideAsync(h, w.GymId);
        }

        var hall = GymMapKit.Floor() with { Outline = GymMapKit.Square() };

        var html = (await RenderAsync(h, w.Owner, w.GymId, Maps(new GymMapDocument([hall])))).Html;

        Assert.Contains("No sections on this floor yet", html, StringComparison.Ordinal);
        Assert.Equal(!hidden, html.Contains("by its grade, on the page Sections", StringComparison.Ordinal));
        Assert.Equal(!hidden, Regex.IsMatch(html, "<details class=\"gym-log-more\"[^>]* open"));
    }

    [Fact]
    public async Task WhoRunsTheGym_StillFindsItsActions()
    {
        using var h = new WallTestHarness();
        var m = await WorldAsync(h);

        var html = (await RenderAsync(h, m.World.Owner, m.World.GymId, m.Maps)).Html;

        Assert.Contains($"href=\"/gyms/{m.World.GymId}/settings\"", html, StringComparison.Ordinal);
        Assert.Contains($"href=\"{GymReports.Href(m.World.GymId)}\"", html, StringComparison.Ordinal);
        Assert.Contains($"href=\"{GymManageSections.Href(m.World.GymId)}\"", html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task AnOpenSection_ShowsItsBoulders_AndKeepsTheGradeLogger_UntilClosed()
    {
        using var h = new WallTestHarness();
        var m = await WorldAsync(h);
        var link = $"href=\"{SectionPage.Href(m.World.GymId, m.World.SectionId)}\"";

        await RenderAsync(h, m.World.Owner, m.World.GymId, m.Maps, "?view=list", whileOpen: async kit =>
        {
            var logger = kit.The<GradeLogger>();
            await kit.TapAsync<GymMapSectionCard>(card => card.OnOpen.InvokeAsync(card.Card), card => card.Card.Id == m.World.SectionId);
            var open = kit.HtmlNow();

            Assert.Matches("<h2[^>]*><a [^>]*>Cave</a></h2>", open);
            Assert.Contains(link, open, StringComparison.Ordinal);
            Assert.Contains("Red one", open, StringComparison.Ordinal);
            var hidden = open[open.IndexOf(List, StringComparison.Ordinal)..open.IndexOf("gym-list-open", StringComparison.Ordinal)];
            Assert.Matches($"^{List}[^>]* hidden", hidden);
            Assert.Contains("id=\"gym-log\"", hidden, StringComparison.Ordinal);
            Assert.Same(logger, kit.The<GradeLogger>());

            await kit.TapAsync<GymMapPart>(part =>
            {
                part.Close();
                return Task.CompletedTask;
            });

            var closed = kit.HtmlNow();
            Assert.DoesNotContain(link, closed, StringComparison.Ordinal);
            Assert.Matches("<h2[^>]*>3 sections</h2>", closed);
            Assert.DoesNotMatch($"{List}[^>]* hidden", closed);
        });
    }

    [Fact]
    public async Task TheAddress_NamesTheFloor_TheSection_AndTheList()
    {
        using var h = new WallTestHarness();
        var m = await WorldAsync(h);

        var attic = (await RenderAsync(h, m.World.Owner, m.World.GymId, m.Maps, $"?floor={m.Attic}")).Html;
        var section = (await RenderAsync(h, m.World.Owner, m.World.GymId, m.Maps, $"?section={m.World.SectionId}")).Html;
        var list = (await RenderAsync(h, m.World.Owner, m.World.GymId, m.Maps, "?view=list")).Html;

        Assert.Contains("Attic has no map yet.", attic, StringComparison.Ordinal);
        Assert.Matches("<h2[^>]*><a [^>]*>Cave</a></h2>", section);
        Assert.Contains("data-initial-page=\"2\"", list, StringComparison.Ordinal);
        Assert.Contains("data-initial-page=\"1\"", section, StringComparison.Ordinal);
        Assert.Contains("data-shows=\"section\"", section, StringComparison.Ordinal);
    }

    [Fact]
    public async Task WhatTheAddressNamesInVain_IsIgnored()
    {
        using var h = new WallTestHarness();
        var m = await WorldAsync(h);

        var plain = (await RenderAsync(h, m.World.Owner, m.World.GymId, m.Maps)).Html;
        var unknown = (await RenderAsync(h, m.World.Owner, m.World.GymId, m.Maps, $"?floor={Guid.NewGuid()}&section={Guid.NewGuid()}&view=tiles")).Html;

        Assert.Equal(plain, unknown);
    }

    // Cave and Slab drawn on the ground floor, Barn on no floor, and an attic with nothing drawn.
    private static async Task<(SectionWorld World, Guid Attic, IGymMapService Maps)> WorldAsync(WallTestHarness h)
    {
        var w = await SectionKit.WorldAsync(h);
        var sections = SectionKit.SectionsAs(h, w.Owner);
        var slab = (await sections.AddAsync(w.GymId, "Slab")).Id;
        await sections.AddAsync(w.GymId, "Barn");
        var attic = new GymMapFloor(Guid.NewGuid(), "Attic", 20, 20, null, [], [], []);
        var ground = GymMapKit.Floor(GymMapKit.Section(w.SectionId), GymMapKit.Section(slab, x: 8));
        return (w, attic.Id, Maps(new GymMapDocument([ground, attic])));
    }

    private static IGymMapService Maps(GymMapDocument? published)
    {
        var maps = Substitute.For<IGymMapService>();
        maps.PublishedAsync(default).ReturnsForAnyArgs(published);
        return maps;
    }

    private static Task<GymPageKit> RenderAsync(
        WallTestHarness h, User who, Guid gymId, IGymMapService maps, string query = "", Func<GymPageKit, Task>? whileOpen = null) =>
        GymPageKit.RenderAsync<GymPage>(h, who, $"gyms/{gymId}{query}", new() { [nameof(GymPage.GymId)] = gymId }, maps: maps, whileOpen: whileOpen);
}
