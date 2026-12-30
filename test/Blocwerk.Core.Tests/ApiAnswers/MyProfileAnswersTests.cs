// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net.Http.Headers;
using Blocwerk.Authentication.Services;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Public;
using Blocwerk.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Blocwerk.Core.Tests.ApiAnswers;

/// <summary>The app's calls on the caller's account, profile and blocks, and on another member's profile.</summary>
public sealed class MyProfileAnswersTests
{
    private static readonly Guid Id = Guid.NewGuid();

    [Fact]
    public async Task OnesProfile_AnswersAsDescribed()
    {
        using var h = await HarnessAsync();
        await using var host = await AnswerHost.StartAsync(h, _ => { });
        using var avatar = new ByteArrayContent([1, 2, 3]);
        avatar.Headers.ContentType = new MediaTypeHeaderValue("image/png");

        await host.AnswersAsDescribedAsync("GET", "/api/v1/me/account");
        await host.AnswersAsDescribedAsync("GET", "/api/v1/me/profile");
        await host.AnswersAsDescribedAsync("PATCH", "/api/v1/me/profile", """{"gradeScale":"v"}""");
        await host.AnswersAsDescribedAsync("PUT", "/api/v1/me/avatar", avatar);
        await host.AnswersAsDescribedAsync("DELETE", "/api/v1/me/avatar");
    }

    [Fact]
    public async Task OnesSecurity_AndAMembersProfile_AnswerAsDescribed()
    {
        using var h = await HarnessAsync();
        h.CurrentUser.GetUserByIdAsync(h.Owner.Id).Returns(h.Owner);
        h.CurrentUser.GetLinkedProvidersAsync().Returns(["apple"]);
        var day = new DateOnly(2026, 12, 29);
        var progression = Substitute.For<IProgressionService>();
        progression.GetProgressionForUserAsync(default, default, default).ReturnsForAnyArgs(new UserProgression(
            620, "6B", 40, 90, ProgressionGroupBy.Week, [new ProgressionBucket(day, day, "Week 53", 620, "6B", 40, 60)]));
        var codes = new RecoveryCodeService(h.CurrentUser, Substitute.For<IAccountReauthService>(), h.DbContextFactory, null!);
        await using var host = await AnswerHost.StartAsync(h, services => services.AddSingleton(progression).AddSingleton(codes));

        await host.AnswersAsDescribedAsync("GET", "/api/v1/me/security");
        await host.AnswersAsDescribedAsync("GET", $"/api/v1/users/{h.Owner.Id}");
    }

    [Fact]
    public async Task BlocksAndTheNotice_AnswerAsDescribed()
    {
        using var h = await HarnessAsync();
        var blocked = new BlockedPerson(Id, "Alex", DateTimeOffset.UtcNow);
        var blocks = Substitute.For<IUserBlockService>();
        blocks.ListAsync(default).ReturnsForAnyArgs([blocked]);
        blocks.BlockAsync(default, default).ReturnsForAnyArgs(blocked);
        var notices = Substitute.For<IPublicWallNoticeService>();
        notices.CurrentAsync(default).ReturnsForAnyArgs(
            new PublicWallNotice(["Test Wall"], true, true, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow));
        await using var host = await AnswerHost.StartAsync(h, services => services.AddSingleton(blocks).AddSingleton(notices));

        await host.AnswersAsDescribedAsync("GET", "/api/v1/me/blocks");
        await host.AnswersAsDescribedAsync("PUT", $"/api/v1/me/blocks/{Id}");
        await host.AnswersAsDescribedAsync("GET", "/api/v1/me/public-wall-notice");
    }

    // The owner with every optional part of a profile set.
    private static async Task<WallTestHarness> HarnessAsync()
    {
        var h = new WallTestHarness();
        h.Owner.CustomDisplayName = "Sam";
        h.Owner.Email = "owner@example.test";
        h.Owner.LoginUsername = "sam";
        h.Owner.AvatarImage = [1, 2, 3];
        h.Owner.AvatarContentType = "image/png";
        h.Owner.TimeZoneId = "Europe/Berlin";
        await h.SeedWallAsync(holdCount: 0);
        h.Owner.HomeWallId = h.WallId;
        return h;
    }
}
