// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net.Http.Headers;
using Blocwerk.Core.Access;
using Blocwerk.Core.Assets;
using Blocwerk.Core.Assets.DataDocs;
using Blocwerk.Core.Public;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.DeviceWrites;
using Blocwerk.Web.Controllers;
using Blocwerk.Web.Endpoints;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.ApiAnswers;

/// <summary>What the app is answered about a wall's settings, its public setting, its gallery and a new wall.</summary>
public sealed class WallSettingsAnswersTests
{
    [Fact]
    public async Task TheSettingsCalls_AnswerAsDescribed()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var panels = Substitute.For<IWallPanelService>();
        panels.GetPanelsAsync(Arg.Any<Guid>()).Returns(new List<WallPanelInfo>());
        var reader = new DeviceWallSettingsReader(h.DbContextFactory, new AssetHashReader(h.DbContextFactory, h.WallService), panels);
        await using var host = await AnswerHost.StartAsync(h, services => services.AddSingleton(h.WallService).AddSingleton(reader));
        var wall = $"/api/v1/walls/{h.WallId}";

        await host.AnswersAsDescribedAsync("PATCH", $"{wall}/settings", """{"description":"Board","angle":40}""");
        await host.AnswersAsDescribedAsync("GET", $"{wall}/settings");
        await host.AnswersAsDescribedAsync("PUT", $"{wall}/in-between-grades", """{"allowed":true}""");
    }

    [Fact]
    public async Task ThePublicSettingsCalls_AnswerAsDescribed()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var publicWall = new PublicWallService(
            h.DbContextFactory, h.CurrentUser, PublicWallsSwitch.On, new DataDocumentStore(), NullLogger<PublicWallService>.Instance);
        await using var host = await AnswerHost.StartAsync(h, services => services
            .AddSingleton<IPublicWallService>(publicWall)
            .AddSingleton(PublicWallsSwitch.On));
        var setting = $"/api/v1/walls/{h.WallId}/public";

        await host.AnswersAsDescribedAsync("GET", setting);
        await host.AnswersAsDescribedAsync(
            "PUT",
            setting,
            """{"isPublic":true,"visitorsSeeTheWall":true,"photosLookedOver":true,"settersAgreed":true}""");
        await host.AnswersAsDescribedAsync("PUT", $"{setting}/leaderboard", """{"shown":true}""");
    }

    [Fact]
    public async Task TheGalleryCalls_AnswerAsDescribed_AReplayToo()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        await using var host = await AnswerHost.StartAsync(h, services => services
            .AddSingleton(h.WallImageService)
            .AddSingleton(h.WallImageStorage)
            .AddSingleton(new DeviceWriteReceiptService(h.DbContextFactory)));
        var gallery = $"/api/v1/walls/{h.WallId}/gallery";
        var upload = $"{gallery}?clientRequestId={Guid.NewGuid()}";

        await host.AnswersAsDescribedAsync("POST", upload, Photo());
        await host.AnswersAsDescribedAsync("POST", upload, Photo());

        await using var db = h.CreateContext();
        var imageId = await db.WallImages.Where(i => i.WallId == h.WallId).Select(i => i.Id).SingleAsync();
        await host.AnswersAsDescribedAsync("DELETE", $"{gallery}/{imageId}?clientRequestId={Guid.NewGuid()}");
    }

    [Fact]
    public async Task ANewWall_AnswersAsDescribed_AReplayToo()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        using var limiter = new DeviceKeyWallCreateRateLimiter();
        await using var host = await AnswerHost.StartAsync(h, services => services
            .AddSingleton(h.WallService)
            .AddSingleton(new DeviceWriteReceiptService(h.DbContextFactory))
            .AddSingleton(limiter));
        var body = $$"""{"clientRequestId":"{{Guid.NewGuid()}}","name":"Attic","description":"Board","angle":40}""";

        await host.AnswersAsDescribedAsync("POST", "/api/v1/walls", body);
        await host.AnswersAsDescribedAsync("POST", "/api/v1/walls", body);
    }

    private static ByteArrayContent Photo()
    {
        var content = new ByteArrayContent(PrivacyPhotos.GpsJpeg());
        content.Headers.ContentType = new MediaTypeHeaderValue("image/jpeg");
        return content;
    }
}
