// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using System.Text.RegularExpressions;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.Public;
using Blocwerk.Web.Components.Pages.Walls;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>The first HTML of a boulder page carries the shape of its photo, so the photo's box does not grow afterwards.</summary>
public sealed partial class BoulderPhotoShapeTests
{
    [Theory]
    [InlineData(1, 1.6)]
    [InlineData(6, 0.625)]
    public async Task TheShape_IsTheOneABrowserShows_AndThePhotoIsReadOnce(ushort orientation, double aspect)
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var panel = await AddPanelAsync(h, TestImages.WithExifOrientation(TestImages.Noise(800, 500), orientation));
        using var cache = new Wall3DViewCache(new Wall3DViewCacheSettings());
        var counter = new PhotoHeaderQueryCounter();
        await using var db = counter.Context(h);

        for (var view = 0; view < 2; view++)
        {
            var shapes = await PhotoShapeReader.ReadAsync(db, h.WallId, [panel], cache, CancellationToken.None);
            Assert.Equal(aspect, shapes[panel], 6);
        }

        Assert.Equal(1, counter.Count);
    }

    /// <summary>What somebody with a share link is told: the shape of the photo the page shows, of no older or unpublished one.</summary>
    [Fact]
    public async Task WithoutPanelsAskedFor_ItIsTheShapeOfTheShownPhotoAlone()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var shown = await AddPanelAsync(h, TestImages.Noise(800, 500));
        await using var db = h.CreateContext();
        var wall = await db.Walls.IgnoreQueryFilters().SingleAsync(x => x.Id == h.WallId);
        var generation = (await db.WallPanels.IgnoreQueryFilters().SingleAsync(p => p.Id == shown)).Generation;
        wall.Photo = TestImages.Noise(500, 500);
        db.WallPanels.AddRange(
            new WallPanel { WallId = h.WallId, Photo = TestImages.Noise(400, 500), PhotoContentType = "image/jpeg", Generation = generation - 1 },
            new WallPanel { WallId = h.WallId, StagedPhoto = TestImages.Noise(300, 500), StagedPhotoContentType = "image/jpeg", Generation = generation + 1 },
            new WallPanel { WallId = h.WallId, Col = 1, Photo = TestImages.Noise(700, 500), PhotoContentType = "image/jpeg", Generation = generation });
        await db.SaveChangesAsync();
        using var cache = new Wall3DViewCache(new Wall3DViewCacheSettings());

        var shapes = await PhotoShapeReader.ReadAsync(db, h.WallId, [], cache, CancellationToken.None);
        var shape = Assert.Single(shapes);
        Assert.Equal(h.WallId, shape.Key);
        Assert.Equal(1.6, shape.Value, 6);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ThePage_CarriesTheShapeOfThePanel_FromItsFirstDrawingOn(bool guest)
    {
        using var w = await VisitorContentWorld.CreateAsync();
        await AddPanelAsync(w.Harness, TestImages.Noise(800, 500));

        var html = await HtmlAsync(w, guest);
        Assert.Equal("--photo-aspect:1.6", Slot().Match(html).Groups[1].Value);
    }

    [Fact]
    public async Task AWallWithoutPanels_HasTheShapeOfItsOwnPhoto_CutToTheWall()
    {
        using var w = await VisitorContentWorld.CreateAsync();
        await using (var db = w.Harness.CreateContext())
        {
            await db.WallPanels.IgnoreQueryFilters().ExecuteDeleteAsync();
            var wall = await db.Walls.IgnoreQueryFilters().SingleAsync(x => x.Id == w.Harness.WallId);
            (wall.Photo, wall.PhotoContentType) = (TestImages.Noise(800, 500), "image/jpeg");
            wall.BorderPoints = [new ShapePoint { Dx = 0.25, Dy = 0 }, new ShapePoint { Dx = 0.75, Dy = 0 }, new ShapePoint { Dx = 0.75, Dy = 1 }, new ShapePoint { Dx = 0.25, Dy = 1 }];
            await db.SaveChangesAsync();
        }

        // Half as wide as the photo, with the little margin the page leaves around a wall.
        var frame = Assert.IsType<double[]>(WallFrame(await w.Harness.WallService.GetWallAsync(w.Harness.WallId)));
        var expected = 1.6 * (frame[2] - frame[0]) / (frame[3] - frame[1]);
        Assert.InRange(expected, 0.8, 1.0);

        var html = await HtmlAsync(w, guest: false);
        var written = Slot().Match(html).Groups[1].Value.Split(':')[1];
        Assert.Equal(expected, double.Parse(written, CultureInfo.InvariantCulture), 4);
    }

    private static IWallStyleService Styles()
    {
        var styles = Substitute.For<IWallStyleService>();
        styles.GetCatalogAsync(default).ReturnsForAnyArgs(BoulderStyleCatalog.BuiltIn);
        return styles;
    }

    private static IBoulderFeedbackService Feedback()
    {
        var feedback = Substitute.For<IBoulderFeedbackService>();
        feedback.GetRatingAsync(default).ReturnsForAnyArgs(new RatingInfo(null, 0, null));
        return feedback;
    }

    private static IGradeVoteService Votes()
    {
        var votes = Substitute.For<IGradeVoteService>();
        votes.GetAsync(default, default).ReturnsForAnyArgs([]);
        return votes;
    }

    private static WallPanelService Panels(WallTestHarness h) => new(
        h.DbContextFactory, h.CurrentUser, h.HoldDetection, Substitute.For<IHoldOverlapMatcher>(), NullLogger<WallPanelService>.Instance);

    [GeneratedRegex("class=\"boulder-view-slot\" style=\"([^\"]*)\"")]
    private static partial Regex Slot();

    private static double[]? WallFrame(Wall? wall) => Blocwerk.Web.Components.Shared.WallFraming.TryComputeFrame(wall!.BorderPoints, wall.Holds.ToList());

    private static async Task<string> HtmlAsync(VisitorContentWorld w, bool guest)
    {
        ICurrentUserService user = guest ? VisitorContentWorld.Nobody() : w.Harness.CurrentUser;
        var given = GuestPageRenderTests.Given(w, user);
        if (!guest)
        {
            given.AddSingleton<IBoulderService>(w.Harness.BoulderService).AddSingleton<IWallService>(w.Harness.WallService)
                .AddSingleton<IWallPanelService>(Panels(w.Harness))
                .AddSingleton<IPhotoShapeReader>(new PhotoShapeReader(w.Harness.DbContextFactory, new Wall3DViewCache(new Wall3DViewCacheSettings())))
                .AddSingleton<IAttemptService>(w.Harness.AttemptService).AddSingleton(w.Harness.WallHoldTypes)
                .AddSingleton(w.Harness.BetaVideoService).AddSingleton(Styles()).AddSingleton(Feedback()).AddSingleton(Votes());
        }

        // A guest's page reads nothing before it is live.
        await using var renderer = new InteractiveHtmlRenderer(new GuestPageServices(given.BuildServiceProvider()), interactive: guest);
        return await renderer.RenderAsync<BoulderDetail>(GuestPageRenderTests.Route(w, w.BoulderId));
    }

    private static async Task<Guid> AddPanelAsync(WallTestHarness h, byte[] photo)
    {
        await using var db = h.CreateContext();
        await db.WallPanels.IgnoreQueryFilters().ExecuteDeleteAsync();
        var generation = await db.Walls.IgnoreQueryFilters().Where(x => x.Id == h.WallId).Select(x => x.CurrentGeneration).SingleAsync();
        var panel = new WallPanel { WallId = h.WallId, Photo = photo, PhotoContentType = "image/jpeg", Generation = generation };
        db.WallPanels.Add(panel);
        await db.SaveChangesAsync();
        return panel.Id;
    }
}
