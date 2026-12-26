// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Gyms.Map;
using Blocwerk.Web.Components.Pages.Gyms;
using Microsoft.EntityFrameworkCore;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>The piece of the gym's map on a section's page, and the other boulders around one that is placed.</summary>
public sealed class SectionMapPageTests
{
    private const string Picture = "section-canvas";
    private const string Unplaced = "no place on the map yet";

    [Fact]
    public async Task ThePictureShows_WithTheUnplacedLineOnlyForWhoManages()
    {
        using var h = new WallTestHarness();
        var w = await SectionBoulderPlaceTests.PublishedAsync(h);
        var placed = await PlacedAsync(h, w, "red", 2, 3);
        var climber = await GymKit.AccountAsync(h, "climber");

        var managing = await PageAsync(h, w, w.Moderator);
        var looking = await PageAsync(h, w, climber);

        Assert.Contains("Map of Cave with its boulders. The list below has them all.", managing.Html, StringComparison.Ordinal);
        Assert.Contains($"1 boulder has {Unplaced}", managing.Html, StringComparison.Ordinal);
        Assert.Contains(Picture, looking.Html, StringComparison.Ordinal);
        Assert.DoesNotContain(Unplaced, looking.Html, StringComparison.Ordinal);
        Assert.Equal(placed, Assert.Single(managing.The<SectionCanvas>().Dots).Id);

        managing.The<SectionMap>().Open(placed);
        Assert.EndsWith($"/gyms/{w.GymId}/boulders/{placed}", managing.Navigation.Uri, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("no map")]
    [InlineData("not drawn")]
    [InlineData("throws")]
    [InlineData("archive")]
    [InlineData("closed")]
    public async Task ElseThePageHasNoPicture_AndStillItsList(string state)
    {
        using var h = new WallTestHarness();
        var w = await SectionBoulderPlaceTests.PublishedAsync(h);
        await PlacedAsync(h, w, "red", 2, 3);

        IGymMapService maps = GymMapKit.MapsAs(h, w.Moderator);
        switch (state)
        {
            case "no map":
                maps = Substitute.For<IGymMapService>();
                break;
            case "throws":
                maps = Substitute.For<IGymMapService>();
                maps.PublishedAsync(default).ThrowsAsyncForAnyArgs(new InvalidOperationException("broken"));
                break;
            case "not drawn":
                await GymMapKit.PublishAsync(h, w.Moderator, w.GymId, GymMapKit.Map(new GymMapSection(w.SectionId, null, null)));
                break;
            case "closed":
                await SectionKit.SectionsAs(h, w.Moderator).SetArchivedAsync(w.SectionId, true);
                break;
        }

        var kit = await PageAsync(h, w, w.Moderator, maps, archive: state == "archive");

        Assert.DoesNotContain(Picture, kit.Html, StringComparison.Ordinal);
        Assert.DoesNotContain(Unplaced, kit.Html, StringComparison.Ordinal);
        Assert.Contains(state == "archive" ? "Archive of Cave" : "Red", kit.Html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task WithoutADot_ThePictureStillShowsWhereTheSectionIs(bool outside)
    {
        using var h = new WallTestHarness();
        var w = await SectionBoulderPlaceTests.PublishedAsync(h);
        if (outside)
        {
            await PlacedAsync(h, w, "red", 2, 3);
            await GymMapKit.PublishAsync(h, w.Moderator, w.GymId, GymMapKit.Map(GymMapKit.Section(w.SectionId, x: 10)));
        }

        var kit = await PageAsync(h, w, w.Moderator);

        Assert.Empty(kit.The<SectionCanvas>().Dots);
        Assert.Contains("Map of Cave and what is around it.", kit.Html, StringComparison.Ordinal);
        Assert.Contains($"1 boulder has {Unplaced}", kit.Html, StringComparison.Ordinal);
    }

    [Fact]
    public async Task TheDotsFollowTheFilter_AndThePictureStays()
    {
        using var h = new WallTestHarness();
        var w = await SectionBoulderPlaceTests.PublishedAsync(h);
        var red = await PlacedAsync(h, w, "red", 2, 3);
        await PlacedAsync(h, w, "blue", 3, 3);

        await PageAsync(h, w, w.Moderator, whileOpen: async kit =>
        {
            Assert.Equal(2, kit.The<SectionCanvas>().Dots.Count);
            await kit.TapAsync<SectionFilter>(f => f.PickAsync("red"));
            Assert.Equal(red, Assert.Single(kit.The<SectionCanvas>().Dots).Id);
        });
    }

    [Fact]
    public async Task WhilePlacing_TheOthersShow_AlsoTheOneJustAdded_NeverItselfOrATakenDownOne()
    {
        using var h = new WallTestHarness();
        var w = await SectionBoulderPlaceTests.PublishedAsync(h);
        var first = await PlacedAsync(h, w, "red", 2, 3);
        var taken = await PlacedAsync(h, w, "blue", 3, 3);
        await using (var db = h.CreateContext())
        {
            await db.Boulders.Where(b => b.Id == taken).ExecuteUpdateAsync(s => s.SetProperty(b => b.TakenDown, BoulderTakeDown.ByGym));
        }

        await GymPageKit.RenderAsync<SectionBoulderAdd>(
            h, w.Moderator, $"gyms/{w.GymId}/sections/{w.SectionId}/add", new() { ["GymId"] = w.GymId, ["SectionId"] = w.SectionId },
            maps: GymMapKit.MapsAs(h, w.Moderator), whileOpen: async kit =>
            {
                Assert.Equal([first], kit.The<SectionCanvas>().Dots.Select(d => d.Id));
                await kit.TapAsync<SectionBoulderForm>(f => f.PickColorAsync("green"));
                await kit.TapAsync<SectionBoulderForm>(f => f.PickGradeAsync("6A"));
                await kit.TapAsync<SectionBoulderSpot>(s => s.SpotTapped(4, 4));
                await kit.TapAsync<SectionBoulderAdd>(p => p.AddAsync());
                Assert.Equal(2, kit.The<SectionCanvas>().Dots.Count);
            });

        await GymPageKit.RenderAsync<SectionBoulderEdit>(
            h, w.Moderator, $"gyms/{w.GymId}/boulders/{first}/edit", new() { ["GymId"] = w.GymId, ["BoulderId"] = first },
            maps: GymMapKit.MapsAs(h, w.Moderator), whileOpen: kit =>
            {
                var other = Assert.Single(kit.The<SectionCanvas>().Dots);
                Assert.Equal(new[] { 4.0, 4.0 }, other.At);
                return Task.CompletedTask;
            });
    }

    private static async Task<Guid> PlacedAsync(WallTestHarness h, SectionWorld w, string color, double x, double y) =>
        (await SectionBoulderServiceTests.BouldersAs(h, w.Moderator).AddAsync(
            w.SectionId, new SectionBoulderInput("6A", color, Place: new SectionBoulderPlaceChange(new SectionBoulderPlace(x, y))))).Id;

    private static Task<GymPageKit> PageAsync(
        WallTestHarness h, SectionWorld w, User who, IGymMapService? maps = null, bool archive = false, Func<GymPageKit, Task>? whileOpen = null) =>
        GymPageKit.RenderAsync<SectionPage>(
            h, who, $"gyms/{w.GymId}/sections/{w.SectionId}{(archive ? "?archive=true" : null)}",
            new() { ["GymId"] = w.GymId, ["SectionId"] = w.SectionId }, maps: maps ?? GymMapKit.MapsAs(h, who), whileOpen: whileOpen);
}
