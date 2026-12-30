// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using System.Text.Json;
using Blocwerk.Contracts.Documents;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Assets.DataDocs;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Geometry.View3D;
using Blocwerk.Core.Public;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.ApiAnswers;
using Blocwerk.Web.Endpoints;
using Blocwerk.Web.Endpoints.Feed;
using Microsoft.AspNetCore.Builder;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using static Blocwerk.Core.Tests.Public.PublicReadKit;

namespace Blocwerk.Core.Tests.Public;

/// <summary>
/// The other read routes a visitor meets, through authentication and the app's own authorization
/// (<see cref="PublicReadPipeline"/>): photos (also at a width), the feed and its stream, the share reads (which give a
/// visitor nothing), keys and a kiosk tablet on a public wall, and a public wall in update mode.
/// </summary>
public sealed class PublicReadRoutePipelineTests
{
    [Fact]
    public async Task Anonymous_ReadsAPublicWallsPanelPhoto_ThroughTheAssetRoute_AndNoOtherWalls()
    {
        using var f = new AssetRouteFixture();
        await f.SeedAsync();
        f.Caller = null;
        await FlagAsync(f.Harness, f.Harness.WallId, true);
        await using var server = await PublicReadPipeline.StartAsync(PublicWallsSwitch.On, f.AddServices, app => app.MapAssets());

        using var photo = await server.Client.GetAsync($"/api/walls/{f.Harness.WallId}/a/{f.Seeded.Panel}");
        using var person = await server.Client.GetAsync($"/api/walls/{f.Harness.WallId}/a/{f.Seeded.Gallery}");
        using var foreign = await server.Client.GetAsync($"/api/walls/{f.Harness.WallId}/a/{f.Seeded.OtherWallPanel}");
        using var privateWall = await server.Client.GetAsync($"/api/walls/{f.Seeded.OtherWallId}/a/{f.Seeded.OtherWallPanel}");

        await DescribedAnswer.AssertAsync(photo);
        Assert.Equal(HttpStatusCode.NotFound, person.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, privateWall.StatusCode);
    }

    [Fact]
    public async Task WithTheSwitchOff_TheAssetRoute_RefusesAnonymous_OnAFlaggedWall()
    {
        using var f = new AssetRouteFixture { PublicWalls = PublicWallsSwitch.Off };
        await f.SeedAsync();
        f.Caller = null;
        await FlagAsync(f.Harness, f.Harness.WallId, true);
        await using var server = await PublicReadPipeline.StartAsync(PublicWallsSwitch.Off, f.AddServices, app => app.MapAssets());

        using var photo = await server.Client.GetAsync($"/api/walls/{f.Harness.WallId}/a/{f.Seeded.Panel}");

        Assert.Equal(HttpStatusCode.Unauthorized, photo.StatusCode);
    }

    [Theory]
    [InlineData(true, HttpStatusCode.OK)]
    [InlineData(false, HttpStatusCode.Unauthorized)]
    public async Task Anonymous_ReadsAPublicWallsFeed_OnlyWhileTheSwitchIsOn(bool switchedOn, HttpStatusCode expected)
    {
        var publicWalls = switchedOn ? PublicWallsSwitch.On : PublicWallsSwitch.Off;
        await using var f = new FeedRouteFixture { PublicWalls = publicWalls };
        await f.StartAsync();
        await FlagAsync(f.Harness, f.WallId, true);
        f.Caller = null;
        await using var server = await PublicReadPipeline.StartAsync(publicWalls, f.AddServices, app => app.MapFeed());
        var after = Uri.EscapeDataString(await f.BeginningAsync());

        using var open = await server.Client.GetAsync($"/api/walls/{f.WallId}/changes?after={after}");
        using var privateWall = await server.Client.GetAsync($"/api/walls/{f.OtherWallId}/changes?after={after}");
        using var stream = await server.Client.GetAsync($"/api/walls/{f.OtherWallId}/feed/stream?after={after}");

        Assert.Equal(expected, open.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, privateWall.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, stream.StatusCode);
    }

    [Theory]
    [InlineData(true, HttpStatusCode.NotFound)]
    [InlineData(false, HttpStatusCode.Unauthorized)]
    public async Task TheShareReads_GiveAVisitorNothing_404WithTheSwitchOn_AndTheOld401WithItOff(bool switchedOn, HttpStatusCode expected)
    {
        var publicWalls = switchedOn ? PublicWallsSwitch.On : PublicWallsSwitch.Off;
        using var f = await DocumentsAsync(isPublic: true);
        f.PublicWalls = publicWalls;
        await using var server = await PublicReadPipeline.StartAsync(
            publicWalls,
            services =>
            {
                f.AddServices(services);
                services.AddSingleton(Substitute.For<IWall3DViewService>());
                services.AddSingleton(Substitute.For<IProgressionService>());
                services.AddSingleton(new BlocwerkSettings());
            },
            app => app.MapShareWallReads());

        using var view3d = await server.Client.GetAsync($"/api/walls/{f.WallId}/view3d");
        using var leaderboard = await server.Client.GetAsync($"/api/walls/{f.WallId}/leaderboard");

        Assert.Equal(expected, view3d.StatusCode);
        Assert.Equal(expected, leaderboard.StatusCode);
    }

    [Theory]
    [InlineData("wall")]
    [InlineData("personal")]
    public async Task AWallKey_AndAPersonalKey_ReadNothingOfAPublicWall(string key)
    {
        using var f = await DocumentsAsync(isPublic: true);
        await using var server = await DocumentServerAsync(f, PublicWallsSwitch.On);

        using var index = await server.Client.SendAsync(PublicReadPipeline.As(key, $"/api/walls/{f.WallId}/docs"));

        Assert.Equal(HttpStatusCode.Forbidden, index.StatusCode);
    }

    [Fact]
    public async Task AKioskTablet_OfAnotherWall_ReadsNothingOfAPublicWall()
    {
        using var f = await DocumentsAsync(isPublic: true);
        f.BindKiosk(f.OtherWallId);
        await using var server = await DocumentServerAsync(f, PublicWallsSwitch.On);

        using var index = await server.Client.GetAsync($"/api/walls/{f.WallId}/docs");

        Assert.Equal(HttpStatusCode.Forbidden, index.StatusCode);
    }

    [Fact]
    public async Task APublicWallInUpdateMode_AnswersAsAPrivateWall_OnDocumentsAndAssets()
    {
        using var f = await DocumentsAsync(isPublic: true);
        await using var server = await DocumentServerAsync(f, PublicWallsSwitch.On);
        using var before = await server.Client.GetAsync($"/api/walls/{f.WallId}/docs");
        var held = JsonSerializer.Deserialize<DataDocumentIndex>(await before.Content.ReadAsByteArrayAsync(), DataDocumentSchema.Options)!.Docs[0];
        await UpdateModeAsync(f.Harness, f.WallId, true);

        using var index = await server.Client.GetAsync($"/api/walls/{f.WallId}/docs");
        using var privateWall = await server.Client.GetAsync($"/api/walls/{f.OtherWallId}/docs");
        using var document = await server.Client.GetAsync($"/api/walls/{f.WallId}/d/{held.Kind}/{held.Sha}");

        Assert.Equal(HttpStatusCode.OK, before.StatusCode);
        Assert.Equal(privateWall.StatusCode, index.StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, index.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, document.StatusCode);

        using var a = new AssetRouteFixture();
        await a.SeedAsync();
        a.Caller = null;
        await FlagAsync(a.Harness, a.Harness.WallId, true);
        await UpdateModeAsync(a.Harness, a.Harness.WallId, true);
        await using var assets = await PublicReadPipeline.StartAsync(PublicWallsSwitch.On, a.AddServices, app => app.MapAssets());
        using var photo = await assets.Client.GetAsync($"/api/walls/{a.Harness.WallId}/a/{a.Seeded.Panel}");
        Assert.Equal(HttpStatusCode.NotFound, photo.StatusCode);
    }

    [Fact]
    public async Task Anonymous_ReadsAPublicWallsPhoto_AtAWidth_AndNoOtherWalls()
    {
        using var f = new AssetRouteFixture();
        await f.SeedAsync();
        f.Caller = null;
        await FlagAsync(f.Harness, f.Harness.WallId, true);
        await using var server = await PublicReadPipeline.StartAsync(PublicWallsSwitch.On, f.AddServices, app => app.MapAssets());
        var width = ImageVariants.Widths[0];

        using var photo = await server.Client.GetAsync($"/api/walls/{f.Harness.WallId}/a/{f.Seeded.Panel}/{width}");
        using var foreign = await server.Client.GetAsync($"/api/walls/{f.Harness.WallId}/a/{f.Seeded.OtherWallPanel}/{width}");
        using var privateWall = await server.Client.GetAsync($"/api/walls/{f.Seeded.OtherWallId}/a/{f.Seeded.OtherWallPanel}/{width}");

        await DescribedAnswer.AssertAsync(photo);
        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, privateWall.StatusCode);
    }

    [Fact]
    public async Task Anonymous_OpensAPublicWallsStream_ThroughThePipeline()
    {
        await using var f = new FeedRouteFixture();
        await f.StartAsync();
        await FlagAsync(f.Harness, f.WallId, true);
        f.Caller = null;
        await using var server = await PublicReadPipeline.StartAsync(PublicWallsSwitch.On, f.AddServices, app => app.MapFeed());
        var after = Uri.EscapeDataString(await f.BeginningAsync());

        using var request = new HttpRequestMessage(HttpMethod.Get, $"/api/walls/{f.WallId}/feed/stream?after={after}");
        using var stream = await server.Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);

        Assert.Equal(HttpStatusCode.OK, stream.StatusCode);
        Assert.Equal("text/event-stream", stream.Content.Headers.ContentType?.MediaType);
        await DescribedAnswer.AssertAsync(stream);
    }
}
