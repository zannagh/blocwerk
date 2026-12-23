// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Kiosk;
using Blocwerk.Authentication.Providers;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Services;
using Blocwerk.Web.Controllers;
using Blocwerk.Web.State;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>Which PIN tries on a wall tablet reach the check at all, asked of the endpoint.</summary>
public sealed class KioskPinEndpointTests : IDisposable
{
    private const string Right = "2468";

    private readonly WallTestHarness h = new();
    private readonly IKioskService pins = Substitute.For<IKioskService>();
    private readonly KioskThrottleRegistry throttle = new();
    private readonly KioskDeviceCookie cookie = new(new EphemeralDataProtectionProvider());
    private readonly IAuthenticationService authentication = Substitute.For<IAuthenticationService>();
    private int checks;

    /// <inheritdoc />
    public void Dispose() => h.Dispose();

    [Fact]
    public async Task FiftyTriesAtOnce_OnlyTheAllowedNumberIsChecked()
    {
        var tablet = await TabletAsync();
        var member = await h.AddMemberAsync("member@test", Blocwerk.Core.Enums.WallRole.Member);
        var answer = new TaskCompletionSource<bool>();
        pins.VerifyPinAsync(default, default, default).ReturnsForAnyArgs(_ =>
        {
            checks++;
            return answer.Task;
        });

        // None of the checks has answered while the others arrive.
        var tries = Enumerable.Range(0, 50).Select(_ => Tablet(tablet).ActAs(member.Id, "0000")).ToList();
        answer.SetResult(false);
        await Task.WhenAll(tries);

        Assert.Equal(KioskThrottleRegistry.MaxAttempts, checks);
    }

    [Fact]
    public async Task TwoKeysOnOneWall_ShareTheMembersCount()
    {
        var (first, second) = (await TabletAsync(), await TabletAsync());
        var member = await MemberAsync(Right);

        for (var i = 0; i < KioskThrottleRegistry.MaxAttempts; i++)
        {
            await Tablet(first).ActAs(member, "0000");
        }

        await Tablet(second).ActAs(member, Right);

        Assert.Equal(KioskThrottleRegistry.MaxAttempts, checks);
        await SignInsAsync(0);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(Right)]
    public async Task AMemberSigningInBetween_LeavesTheTabletsCountAsItWas(string? pin)
    {
        var tablet = await TabletAsync();
        var own = await MemberAsync(pin);

        for (var i = 0; i < 15; i++)
        {
            await Tablet(tablet).ActAs(own, pin);
            await Tablet(tablet).ActAs(await MemberAsync(Right), "0000");
        }

        await SignInsAsync(15);
        await Tablet(tablet).ActAs(own, pin);
        await SignInsAsync(15);
        Assert.Equal(30, checks);
    }

    private Task SignInsAsync(int count) =>
        authentication.ReceivedWithAnyArgs(count).SignInAsync(default!, default, default!, default);

    // A member whose PIN is `pin` (null: none), as the service answers for them.
    private async Task<Guid> MemberAsync(string? pin)
    {
        var user = await h.AddMemberAsync($"{Guid.NewGuid():N}@test", Blocwerk.Core.Enums.WallRole.Member);
        h.CurrentUser.GetUserByIdAsync(user.Id).Returns(user);
        pins.VerifyPinAsync(h.WallId, user.Id, Arg.Any<string?>()).Returns(call =>
        {
            checks++;
            return call.ArgAt<string?>(2) == pin;
        });
        return user.Id;
    }

    // Registers a tablet with a key of its own and returns its cookie.
    private async Task<string> TabletAsync()
    {
        if (h.WallId == Guid.Empty)
        {
            await h.SeedWallAsync(holdCount: 0);
        }

        var (key, _) = await h.ApiKeyService.CreateKioskKeyAsync(h.WallId, h.Owner.Id, "Tablet", null);
        var http = new DefaultHttpContext();
        cookie.Write(http, key.Id, h.WallId);
        return http.Response.Headers.SetCookie.ToString().Split(';')[0];
    }

    private KioskController Tablet(string deviceCookie)
    {
        var http = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection().AddSingleton(authentication).BuildServiceProvider(),
        };
        http.Request.Headers.Cookie = deviceCookie;
        var accessor = Substitute.For<IHttpContextAccessor>();
        accessor.HttpContext.Returns(http);
        var pending = new KioskPendingAttemptLogger(
            Substitute.For<IBoulderService>(),
            Substitute.For<IAttemptService>(),
            new CookieAuthenticationStateProvider(accessor),
            NullLogger<KioskPendingAttemptLogger>.Instance);
        return new KioskController(
            h.ApiKeyService,
            pins,
            h.CurrentUser,
            pending,
            Substitute.For<IKioskContext>(),
            cookie,
            new KioskKeyValidator(h.DbContextFactory),
            throttle,
            new KioskPairingRegistry(),
            NullLogger<KioskController>.Instance)
        {
            ControllerContext = new ControllerContext { HttpContext = http },
        };
    }
}
