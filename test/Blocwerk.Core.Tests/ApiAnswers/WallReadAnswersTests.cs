// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.View3D;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Assets;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Geometry.View3D;
using Blocwerk.Core.Services;
using Blocwerk.Core.Visits;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.ApiAnswers;

/// <summary>The app's reads of its walls and of one wall's cards, panels, links and 3D view.</summary>
public sealed class WallReadAnswersTests
{
    [Fact]
    public async Task TheWallList_AndTheWallsCards_AnswerAsDescribed()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        await SeedCardsAsync(h);
        var hashes = Substitute.For<IAssetHashReader>();
        hashes.WallPhotosAsync(default!, default).ReturnsForAnyArgs(new Dictionary<Guid, string> { [h.WallId] = "abc" });
        var progression = Substitute.For<IProgressionService>();
        progression.GetWallLeaderboardAsync(h.WallId)
            .Returns(new List<WallLeaderboardEntry> { new(h.Owner.Id, "Owner", true, "6A", 10, 20, 30) });
        await using var host = await AnswerHost.StartAsync(h, services => services
            .AddSingleton(h.WallService)
            .AddSingleton(hashes)
            .AddSingleton<IActivityLogService>(new ActivityLogService(h.DbContextFactory, h.CurrentUser))
            .AddSingleton(progression)
            .AddSingleton(h.WallTemperatureService));
        var wall = $"/api/v1/walls/{h.WallId}";

        await host.AnswersAsDescribedAsync("GET", "/api/v1/me/walls");
        await host.AnswersAsDescribedAsync("GET", $"{wall}/activity");
        await host.AnswersAsDescribedAsync("GET", $"{wall}/boulder-meta");
        await host.AnswersAsDescribedAsync("GET", $"{wall}/leaderboard");
        await host.AnswersAsDescribedAsync("GET", $"{wall}/temperature");
    }

    [Fact]
    public async Task TheWallsPanelsAndHoldLinks_AnswerAsDescribed()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var panel = new WallPanelInfo(Guid.NewGuid(), 0, 0, true, false, 0, false, PhotoSha: "abc");
        var panels = Substitute.For<IWallPanelService>();
        panels.GetPanelsAsync(h.WallId, 0, Arg.Any<CancellationToken>()).Returns(new List<WallPanelInfo> { panel });
        panels.GetPanelsAsync(h.WallId).Returns(new List<WallPanelInfo> { panel });
        panels.GetHoldLinksAsync(h.WallId).Returns(new List<HoldLinkPair> { new(Guid.NewGuid(), Guid.NewGuid()) });
        await using var host = await AnswerHost.StartAsync(h, services => services.AddSingleton(panels));
        var wall = $"/api/v1/walls/{h.WallId}";

        await host.AnswersAsDescribedAsync("GET", $"{wall}/generations/0/panels");
        await host.AnswersAsDescribedAsync("GET", $"{wall}/hold-links");
    }

    [Fact]
    public async Task The3DViewsStatus_AndItsSession_AnswerAsDescribed()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var views = Substitute.For<IWall3DViewService>();
        views.StatusAsync(h.WallId, Arg.Any<CancellationToken>()).Returns(Wall3DViewStatus.Ok);
        await using var host = await AnswerHost.StartAsync(h, services => services
            .AddSingleton(views)
            .AddSingleton(new View3DSessionStore(h.DbContextFactory, NullLogger<View3DSessionStore>.Instance))
            .AddSingleton(new View3DSessionToken(new EphemeralDataProtectionProvider()))
            .AddSingleton(new BlocwerkSettings()));
        var view = $"/api/v1/walls/{h.WallId}/view3d";

        await host.AnswersAsDescribedAsync("GET", view);
        await host.AnswersAsDescribedAsync("POST", $"{view}/session", "{}");
    }

    // One row of each card, with its optional values set.
    private static async Task SeedCardsAsync(WallTestHarness h)
    {
        var member = await h.AddMemberAsync("member@test", WallRole.Member);
        await using var db = h.CreateContext();
        var boulder = new Boulder { WallId = h.WallId, Name = "Red one", CreatedByUserId = h.Owner.Id };
        db.Boulders.Add(boulder);
        db.BoulderSetters.Add(new BoulderSetter { BoulderId = boulder.Id, UserId = member.Id });
        db.AddRange(
            new ActivityLogEntry
            {
                WallId = h.WallId,
                BoulderId = boulder.Id,
                UserId = h.Owner.Id,
                SubjectUserId = member.Id,
                Type = ActivityType.BoulderCreated,
                Details = "Red one",
            },
            new WallTemperatureReading { WallId = h.WallId, TemperatureCelsius = 18, RecordedAt = DateTimeOffset.UtcNow.AddMinutes(-5) });
        await db.SaveChangesAsync();
    }
}
