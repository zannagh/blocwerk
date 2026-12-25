// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Gyms;
using Blocwerk.Core.Gyms.Map;
using Blocwerk.Web.Components.Pages.Gyms;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>The place on the map in the form of a section's boulder.</summary>
public sealed class SectionBoulderPlaceFormTests
{
    private const string Block = "Place on the map";
    private const string TakeOff = "Take it off the map";

    [Fact]
    public async Task Adding_HandsOverAPlaceOnlyWhenOneWasTapped_AndStartsWithoutOneAgain()
    {
        using var h = new WallTestHarness();
        var w = await SectionBoulderPlaceTests.PublishedAsync(h);
        await AddPageAsync(h, w, GymMapKit.MapsAs(h, w.Moderator), async kit =>
        {
            var form = kit.The<SectionBoulderForm>();
            await kit.TapAsync<SectionBoulderForm>(f => f.PickColorAsync("red"));
            await kit.TapAsync<SectionBoulderForm>(f => f.PickGradeAsync("6A"));
            Assert.Contains(Block, kit.HtmlNow(), StringComparison.Ordinal);
            Assert.DoesNotContain(TakeOff, kit.HtmlNow(), StringComparison.Ordinal);
            Assert.Null(form.Input().Place);

            await kit.TapAsync<SectionBoulderSpot>(s => s.SpotTapped(2, 3));
            Assert.Equal(new SectionBoulderPlaceChange(new SectionBoulderPlace(2, 3)), form.Input().Place);
            Assert.Contains(TakeOff, kit.HtmlNow(), StringComparison.Ordinal);

            await kit.TapAsync<SectionBoulderAdd>(p => p.AddAsync());
            Assert.Equal(new SectionBoulderPlace(2, 3), Assert.Single(kit.The<SectionBoulderAdd>().Added).Place);
            Assert.Null(form.Place);
            Assert.DoesNotContain(TakeOff, kit.HtmlNow(), StringComparison.Ordinal);
            await kit.TapAsync<SectionBoulderForm>(f => f.PickColorAsync("red"));
            Assert.Null(form.Input().Place);
        });
    }

    [Fact]
    public async Task Editing_ShowsTodaysPlace_AndTakesItAwayWhenAsked()
    {
        using var h = new WallTestHarness();
        var w = await SectionBoulderPlaceTests.PublishedAsync(h);
        var id = await PlacedAsync(h, w);
        await EditPageAsync(h, w, id, async kit =>
        {
            var form = kit.The<SectionBoulderForm>();
            Assert.Equal(new SectionBoulderPlace(2, 3), form.Place);
            Assert.Null(form.Input().Place);

            await kit.TapAsync<SectionBoulderSpot>(s => s.TakeOffAsync());

            Assert.Equal(new SectionBoulderPlaceChange(null), form.Input().Place);
            Assert.DoesNotContain(TakeOff, kit.HtmlNow(), StringComparison.Ordinal);
        });
    }

    [Fact]
    public async Task APlaceOutsideTheSectionAsDrawnNow_DoesNotShow_AndIsLeftAlone()
    {
        using var h = new WallTestHarness();
        var w = await SectionBoulderPlaceTests.PublishedAsync(h);
        var id = await PlacedAsync(h, w);
        await GymMapKit.PublishAsync(h, w.Moderator, w.GymId, GymMapKit.Map(GymMapKit.Section(w.SectionId, x: 10)));

        await EditPageAsync(h, w, id, async kit =>
        {
            Assert.Null(kit.The<SectionBoulderForm>().Place);
            Assert.DoesNotContain(TakeOff, kit.HtmlNow(), StringComparison.Ordinal);
            await kit.TapAsync<SectionBoulderEdit>(p => p.SaveAsync());
        });

        Assert.Equal(new SectionBoulderPlace(2, 3), (await SectionBoulderServiceTests.BouldersAs(h, w.Moderator).GetAsync(id))!.Boulder.Place);
    }

    [Theory]
    [InlineData("no map")]
    [InlineData("not drawn")]
    [InlineData("throws")]
    public async Task WithoutADrawnSection_TheFormSaysNothingOfAMap_AndWorks(string state)
    {
        using var h = new WallTestHarness();
        var w = await SectionKit.WorldAsync(h);
        IGymMapService maps = GymMapKit.MapsAs(h, w.Moderator);
        if (state == "not drawn")
        {
            await GymMapKit.PublishAsync(h, w.Moderator, w.GymId, GymMapKit.Map(new GymMapSection(w.SectionId, null, null)));
        }
        else if (state == "throws")
        {
            maps = Substitute.For<IGymMapService>();
            maps.PublishedAsync(default).ThrowsAsyncForAnyArgs(new InvalidOperationException("broken"));
        }

        var kit = await AddPageAsync(h, w, maps);

        Assert.DoesNotContain(Block, kit.Html, StringComparison.Ordinal);
        Assert.Contains("Add boulder", kit.Html, StringComparison.Ordinal);
        Assert.Contains("boulder-form-colors", kit.Html, StringComparison.Ordinal);
    }

    private static async Task<Guid> PlacedAsync(WallTestHarness h, SectionWorld w) =>
        (await SectionBoulderServiceTests.BouldersAs(h, w.Moderator).AddAsync(
            w.SectionId, new SectionBoulderInput("6A", "red", Place: new SectionBoulderPlaceChange(new SectionBoulderPlace(2, 3))))).Id;

    private static Task<GymPageKit> AddPageAsync(WallTestHarness h, SectionWorld w, IGymMapService maps, Func<GymPageKit, Task>? whileOpen = null) =>
        GymPageKit.RenderAsync<SectionBoulderAdd>(
            h, w.Moderator, $"gyms/{w.GymId}/sections/{w.SectionId}/add", new() { ["GymId"] = w.GymId, ["SectionId"] = w.SectionId },
            maps: maps, whileOpen: whileOpen);

    private static Task<GymPageKit> EditPageAsync(WallTestHarness h, SectionWorld w, Guid boulderId, Func<GymPageKit, Task> whileOpen) =>
        GymPageKit.RenderAsync<SectionBoulderEdit>(
            h, w.Moderator, $"gyms/{w.GymId}/boulders/{boulderId}/edit", new() { ["GymId"] = w.GymId, ["BoulderId"] = boulderId },
            maps: GymMapKit.MapsAs(h, w.Moderator), whileOpen: whileOpen);
}
