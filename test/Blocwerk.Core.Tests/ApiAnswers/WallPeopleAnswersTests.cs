// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Assets;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.Moderation;
using Blocwerk.Core.Visits;
using Blocwerk.Web.Controllers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.ApiAnswers;

/// <summary>What the app is answered about a wall's members, its links and its reports.</summary>
public sealed class WallPeopleAnswersTests
{
    [Fact]
    public async Task TheMembersCalls_AnswerAsDescribed()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var member = await h.AddMemberAsync("member@test", WallRole.Member);
        var reader = new DeviceWallSettingsReader(
            h.DbContextFactory, new AssetHashReader(h.DbContextFactory, h.WallService), Substitute.For<IWallPanelService>());
        await using var host = await AnswerHost.StartAsync(h, services => services.AddSingleton(h.WallService).AddSingleton(reader));
        var members = $"/api/v1/walls/{h.WallId}/members";

        await host.AnswersAsDescribedAsync("GET", members);
        await host.AnswersAsDescribedAsync("PUT", $"{members}/{member.Id}/role", """{"role":"Moderator"}""");
    }

    [Fact]
    public async Task TheLinkCalls_AnswerAsDescribed()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var visits = new WallVisitService(h.DbContextFactory, h.CurrentUser, NullLogger<WallVisitService>.Instance);
        await using var host = await AnswerHost.StartAsync(h, services => services
            .AddSingleton(h.WallService)
            .AddSingleton<IWallVisitService>(visits)
            .AddSingleton(new BlocwerkSettings()));
        var wall = $"/api/v1/walls/{h.WallId}";

        await host.AnswersAsDescribedAsync("POST", $"{wall}/invite-link");
        await host.AnswersAsDescribedAsync("POST", $"{wall}/invite-link/rotate");
        await host.AnswersAsDescribedAsync("POST", $"{wall}/visit-links");

        var token = await h.WallService.GetOrCreateJoinTokenAsync(h.WallId);
        var join = $"/api/v1/join/{Uri.EscapeDataString(token)}";
        await host.AnswersAsDescribedAsync("GET", join);
        await host.AnswersAsDescribedAsync("POST", join);
    }

    [Fact]
    public async Task TheReportCalls_AnswerAsDescribed()
    {
        using var h = new WallTestHarness();
        var s = await ModerationScenario.SeedAsync(h);
        var second = await ContentReportFilingTests.CommentByAsync(h, s.BoulderId, s.Member.Id);
        var reports = ModerationScenario.Reports(h);
        await using var host = await AnswerHost.StartAsync(h, services => services
            .AddSingleton<IContentReportService>(reports)
            .AddSingleton<ICommentService>(ModerationScenario.Comments(h)));
        var queue = $"/api/v1/walls/{h.WallId}/reports";
        var dismissed = await reports.FileAsync(ModerationScenario.About(s.CommentId, note: "rude"));

        await host.AnswersAsDescribedAsync(
            "POST",
            "/api/v1/reports",
            $$"""{"kind":"Comment","targetId":"{{second}}","reason":"Spam","note":"again"}""");
        await host.AnswersAsDescribedAsync("GET", queue);
        await host.AnswersAsDescribedAsync("POST", $"{queue}/{dismissed.Id}/dismiss");

        // Filing what is already open answers the open report.
        var removed = await reports.FileAsync(ModerationScenario.About(second));
        await host.AnswersAsDescribedAsync("POST", $"{queue}/{removed.Id}/remove");
    }
}
