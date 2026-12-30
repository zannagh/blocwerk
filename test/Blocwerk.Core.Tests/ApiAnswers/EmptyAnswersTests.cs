// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Apple;
using Blocwerk.Core.AppleSignIn;
using Blocwerk.Core.Capture.Scan;
using Blocwerk.Core.Capture.Scan.Processing;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Gyms;
using Blocwerk.Core.Refresh;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.Apns;
using Blocwerk.Core.Services.Health;
using Blocwerk.Core.Tests.Apns;
using Blocwerk.Core.Tests.Gyms;
using Blocwerk.Web.Controllers;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.ApiAnswers;

/// <summary>The app's calls that answer with a status alone: 204, or 202 for an update's sort and start.</summary>
public sealed class EmptyAnswersTests
{
    private static readonly Guid Id = Guid.NewGuid();

    [Fact]
    public async Task TheAccountsCalls_AnswerEmpty()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var apple = Substitute.For<IAppleSignInService>();
        apple.LinkAsync(default, default, default, default, default).ReturnsForAnyArgs(AppleLinkOutcome.Linked);
        await using var host = await AnswerHost.StartAsync(h, services => services
            .AddSingleton(apple)
            .AddSingleton(new AppleAppCodes(null!, null!, null!, NullLogger<AppleAppCodes>.Instance))
            .AddSingleton(new ApnsDeviceRegistry(h.RootContextFactory)));

        await host.AnswersAsDescribedAsync("POST", "/api/v1/me/apple", """{"identityToken":"token","nonce":"nonce"}""");
        await host.AnswersAsDescribedAsync("DELETE", "/api/v1/me/apple");
        await host.AnswersAsDescribedAsync("PUT", "/api/v1/me/devices/apns", $$"""{"token":"{{ApnsTestData.Token(1)}}"}""");
        await host.AnswersAsDescribedAsync("DELETE", "/api/v1/me/devices/apns");
        await host.AnswersAsDescribedAsync("DELETE", $"/api/v1/me/blocks/{Id}");
        await host.AnswersAsDescribedAsync("POST", "/api/v1/me/public-wall-notice/seen", """{"asOf":"2026-12-30T08:00:00Z"}""");
        await host.AnswersAsDescribedAsync("POST", "/api/v1/me/terms");
        await host.AnswersAsDescribedAsync("DELETE", "/api/v1/me/api-key");
    }

    [Fact]
    public async Task TheCallsOnOnesOwnClimbing_AnswerEmpty()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var health = Substitute.For<IHealthTimeService>();
        health.SetTimeAsync(default, default!, default).ReturnsForAnyArgs(HealthTimeOutcome.Saved);
        health.ClearTimeAsync(default, default).ReturnsForAnyArgs(true);
        var ascents = Substitute.For<IGymAscentService>();
        ascents.DeleteWithoutGymAsync(default, default).ReturnsForAnyArgs(true);
        ascents.DeleteMineAsync(default, default, default).ReturnsForAnyArgs(true);
        await using var host = await AnswerHost.StartAsync(h, services => services.AddSingleton(health).AddSingleton(ascents));

        await host.AnswersAsDescribedAsync(
            "PUT",
            $"/api/v1/me/activities/{Id}/time",
            """{"revision":1,"start":"2026-12-29T18:00:00+01:00","end":"2026-12-29T19:00:00+01:00"}""");
        await host.AnswersAsDescribedAsync("DELETE", $"/api/v1/me/activities/{Id}/time");
        await host.AnswersAsDescribedAsync("POST", "/api/v1/me/sessions/end");
        await host.AnswersAsDescribedAsync("DELETE", $"/api/v1/me/attempts/{Id}");
        await host.AnswersAsDescribedAsync("DELETE", $"/api/v1/me/grade-ascents/{Id}");
        await host.AnswersAsDescribedAsync("DELETE", $"/api/v1/gyms/{Id}/ascents/{Id}");
        await host.AnswersAsDescribedAsync("DELETE", $"/api/v1/me/training/hangboard/{Id}");
        await host.AnswersAsDescribedAsync("DELETE", $"/api/v1/me/training/pullups/{Id}");
        await host.AnswersAsDescribedAsync("DELETE", $"/api/v1/me/training/hangboard/by-key/{Id}");
        await host.AnswersAsDescribedAsync("DELETE", $"/api/v1/me/training/pullups/by-key/{Id}");
    }

    [Fact]
    public async Task TheTeamsCallsInAGym_AnswerEmpty()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var w = await SectionKit.WorldAsync(h);
        await using var host = await AnswerHost.StartAsync(h, services => services
            .AddSingleton<IGymSectionService>(SectionKit.SectionsAs(h, w.Moderator))
            .AddSingleton<ISectionBoulderService>(SectionBoulderServiceTests.BouldersAs(h, w.Moderator)));
        var gym = $"/api/v1/gyms/{w.GymId}";

        await host.AnswersAsDescribedAsync("POST", $"{gym}/boulders/{w.BoulderId}/archive");
        await host.AnswersAsDescribedAsync("POST", $"{gym}/boulders/{w.BoulderId}/bring-back");
        await host.AnswersAsDescribedAsync("PUT", $"{gym}/sections/{w.SectionId}", """{"name":"Roof"}""");
        await host.AnswersAsDescribedAsync("POST", $"{gym}/sections/{w.SectionId}/close");
        await host.AnswersAsDescribedAsync("POST", $"{gym}/sections/{w.SectionId}/open");
        await host.AnswersAsDescribedAsync("DELETE", $"/api/v1/gyms/claims/{Id}");
    }

    [Fact]
    public async Task TheOwnersCallsOnAWall_AnswerEmpty()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var comment = await CommentAsync(h);
        var scans = Substitute.For<IWallScanService>();
        scans.MayDeleteAsync(default).ReturnsForAnyArgs(true);
        var processing = Substitute.For<IWallScanProcessService>();
        processing.MayProcessAsync(default, default).ReturnsForAnyArgs(true);
        await using var host = await AnswerHost.StartAsync(h, services => services.AddSingleton(scans).AddSingleton(processing));
        var wall = $"/api/v1/walls/{h.WallId}";

        await host.AnswersAsDescribedAsync("DELETE", $"{wall}/comments/{comment}");
        await host.AnswersAsDescribedAsync("DELETE", $"{wall}/members/{Id}");
        await host.AnswersAsDescribedAsync("POST", $"{wall}/leave");
        await host.AnswersAsDescribedAsync("DELETE", $"{wall}/scans/{Id}");
        await host.AnswersAsDescribedAsync("POST", $"{wall}/scans/{Id}/proposed-model/discard", "{}");
        await host.AnswersAsDescribedAsync("POST", $"{wall}/start-again", $$"""{"scanId":"{{Id}}"}""");
        await host.AnswersAsDescribedAsync("POST", $"{wall}/update-undo", $$"""{"recordId":"{{Id}}","version":"1"}""");
        await host.AnswersAsDescribedAsync("DELETE", wall, """{"confirmName":"Test Wall"}""");
    }

    [Fact]
    public async Task AWallUpdatesCalls_AnswerEmpty()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var refreshes = Substitute.For<IWallRefreshService>();
        refreshes.PeekCurrentAsync(h.WallId).Returns(new WallRefreshView(
            Id, h.WallId, WallRefreshStatus.ReadyToStart, [], [], [], [], null, null, false, null, DateTimeOffset.UtcNow));
        var audit = new ApiWriteAudit(new ChangeJournal(h.CreateContext), h.CurrentUser, NullLogger<ApiWriteAudit>.Instance);
        await using var host = await AnswerHost.StartAsync(h, services => services.AddSingleton(refreshes).AddSingleton(audit));
        var run = $"/api/walls/{h.WallId}/refresh/{Id}";

        await host.AnswersAsDescribedAsync("POST", $"{run}/sort");
        await host.AnswersAsDescribedAsync("POST", $"{run}/start", "{}");
        await host.AnswersAsDescribedAsync("DELETE", run);
    }

    private static async Task<Guid> CommentAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        var boulder = new Boulder { WallId = h.WallId, Name = "Red one", CreatedByUserId = h.Owner.Id };
        var comment = new BoulderComment { BoulderId = boulder.Id, UserId = h.Owner.Id, Text = "Nice" };
        db.Boulders.Add(boulder);
        db.BoulderComments.Add(comment);
        await db.SaveChangesAsync();
        return comment.Id;
    }
}
