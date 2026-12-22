// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Claims;
using Blocwerk.Authentication.Services;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.Gyms;
using Blocwerk.Core.Tests.OAuthFlow;
using Blocwerk.Web.Endpoints.Feed;
using Blocwerk.Web.State;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>What the button stores and deletes, what a merge keeps of it, and what an open page does.</summary>
public sealed class SignOutEverywhereServiceTests : IDisposable
{
    private readonly WallTestHarness h = new();
    private readonly ManualClock clock = new(DateTimeOffset.UtcNow);

    public void Dispose() => h.Dispose();

    [Fact]
    public async Task TheButton_StopsTheNotificationsOfTheirBrowsers_AndLeavesAppsKeysAndOtherPeopleAlone()
    {
        await h.SeedWallAsync();
        var other = await h.AddMemberAsync("other@test", WallRole.Member);
        await using (var db = h.CreateContext())
        {
            db.AddRange(Push(h.Owner), Push(other), new ApiKey { UserId = h.Owner.Id, Name = "App", KeyHash = "hash", Prefix = "pre" });
            await db.SaveChangesAsync();
        }

        var states = Substitute.For<IAccountSessionStates>();
        await Service(states: states).EndAllAsync();

        await using var after = h.CreateContext();
        Assert.Equal(other.Id, (await after.PushSubscriptions.SingleAsync()).UserId);
        Assert.Null((await after.ApiKeys.SingleAsync()).RevokedAt);
        Assert.NotNull((await after.Users.SingleAsync(u => u.Id == h.Owner.Id)).SessionsEndedAt);
        Assert.Null((await after.Users.SingleAsync(u => u.Id == other.Id)).SessionsEndedAt);
        states.Received(1).Forget(h.Owner.Id);
    }

    [Fact]
    public async Task ATablet_AndASessionOfAnApiKey_CannotPressIt()
    {
        await h.SeedWallAsync();
        var kiosk = Substitute.For<IKioskContext>();
        kiosk.IsKiosk.Returns(true);
        var key = Substitute.For<IApiKeySessionContext>();
        key.IsApiKeySession.Returns(true);

        await Assert.ThrowsAsync<KioskRestrictedException>(() => Service(kiosk).EndAllAsync());
        await Assert.ThrowsAsync<ApiKeySessionRestrictedException>(() => Service(key: key).EndAllAsync());

        await using var db = h.CreateContext();
        Assert.Null((await db.Users.SingleAsync(u => u.Id == h.Owner.Id)).SessionsEndedAt);
    }

    /// <summary>A session of either account that was ended must not come back to life by joining them.</summary>
    [Theory]
    [InlineData(-1, -5, -1)]
    [InlineData(-5, -1, -1)]
    [InlineData(-5, null, -5)]
    [InlineData(null, -5, -5)]
    [InlineData(null, null, null)]
    public async Task TwoAccountsBecomeOne_AndTheLaterMomentCounts(int? source, int? target, int? expected)
    {
        await h.SeedWallAsync();
        var now = clock.GetUtcNow();
        var from = await GymKit.AccountAsync(h, "source");
        var to = await GymKit.AccountAsync(h, "target");
        await using (var db = h.CreateContext())
        {
            foreach (var (user, minutes) in new[] { (from, source), (to, target) })
            {
                DateTimeOffset? at = minutes is { } m ? now.AddMinutes(m) : null;
                await db.Users.Where(u => u.Id == user.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.SessionsEndedAt, at));
            }
        }

        var states = Substitute.For<IAccountSessionStates>();
        await new AccountMergeService(h.DbContextFactory, NullLogger<AccountMergeService>.Instance, states).MergeUsersAsync(from.Id, to.Id);

        await using var after = h.CreateContext();
        DateTimeOffset? kept = expected is { } e ? now.AddMinutes(e) : null;
        Assert.Equal(kept, (await after.Users.SingleAsync(u => u.Id == to.Id)).SessionsEndedAt);
        states.Received().Forget(to.Id);
    }

    /// <summary>An open page makes no request, so its cookie is never read: the click is dropped and the page leaves.</summary>
    [Theory]
    [InlineData("ended")]
    [InlineData("suspended")]
    [InlineData("live")]
    [InlineData("ended by this page")]
    public async Task AnOpenPage_DropsTheClick_AndLeaves_OnceItsSessionIsOver(string what)
    {
        await h.SeedWallAsync();
        var session = new ClaimsPrincipal(new ClaimsIdentity([new Claim("uid", h.Owner.Id.ToString())], CookieAuthenticationDefaults.AuthenticationScheme));
        await using (var db = h.CreateContext())
        {
            await db.Users.Where(u => u.Id == h.Owner.Id && what.StartsWith("ended")).ExecuteUpdateAsync(s => s.SetProperty(u => u.SessionsEndedAt, clock.GetUtcNow()));
            await db.Users.Where(u => u.Id == h.Owner.Id && what == "suspended").ExecuteUpdateAsync(s => s.SetProperty(u => u.SuspendedAt, clock.GetUtcNow()));
        }

        var pageState = Substitute.For<AuthenticationStateProvider>();
        pageState.GetAuthenticationStateAsync().Returns(new AuthenticationState(session));
        var navigation = new RootNavigation();
        var own = new OwnSignOut(clock);
        if (what == "ended by this page")
        {
            own.Begin();
        }

        var check = new BrowserSessionCheck(new AccountSessionStates(h.RootContextFactory, clock), h.RootContextFactory, clock, NullLogger<BrowserSessionCheck>.Instance);
        var page = new BrowserSessionCircuitHandler(
            pageState, check, h.CurrentUser, navigation, own, NullLogger<BrowserSessionCircuitHandler>.Instance);
        var clicks = 0;
        var click = page.CreateInboundActivityHandler(_ =>
        {
            clicks++;
            return Task.CompletedTask;
        });

        await click(null!);
        await click(null!);

        Assert.Equal(what == "live" ? 2 : 0, clicks);
        Assert.Equal(what is "ended" or "suspended" ? [BrowserSessionCircuitHandler.EndedPath] : [], navigation.WentTo);

        // The page's own page load was lost: the next click leaves after all.
        clock.Advance(OwnSignOut.Longest);
        await click(null!);
        Assert.Equal(what == "live" ? [] : [BrowserSessionCircuitHandler.EndedPath], navigation.WentTo);
    }

    /// <summary>An open stream read its cookie when it began, so the session is asked again with each access check.</summary>
    [Fact]
    public async Task AnOpenStream_IsOver_OnceItsSessionIs()
    {
        await using var f = new FeedRouteFixture();
        await f.Harness.SeedWallAsync();
        var states = new AccountSessionStates(f.Harness.RootContextFactory, clock);
        var services = new ServiceCollection();
        f.AddServices(services);
        services.AddSingleton(new BrowserSessionCheck(states, f.Harness.RootContextFactory, clock, NullLogger<BrowserSessionCheck>.Instance));
        var owner = f.Harness.Owner.Id;
        var http = new DefaultHttpContext
        {
            RequestServices = services.BuildServiceProvider(),
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("uid", owner.ToString())], CookieAuthenticationDefaults.AuthenticationScheme)),
        };
        f.Caller = f.Harness.Owner;

        Assert.NotNull(await FeedRequestAccess.AgainForWallAsync(http, f.WallId, null, CancellationToken.None));
        await using (var db = f.Harness.CreateContext())
        {
            await db.Users.Where(u => u.Id == owner).ExecuteUpdateAsync(s => s.SetProperty(u => u.SessionsEndedAt, clock.GetUtcNow()));
        }

        states.Forget(owner);
        Assert.Null(await FeedRequestAccess.AgainForWallAsync(http, f.WallId, null, CancellationToken.None));
    }

    private static PushSubscription Push(User user) => new() { UserId = user.Id, Endpoint = $"https://push.test/{user.Id}", P256dh = "p", Auth = "a" };

    private SignOutEverywhereService Service(IKioskContext? kiosk = null, IApiKeySessionContext? key = null, IAccountSessionStates? states = null) => new(
        h.DbContextFactory,
        h.CurrentUser,
        states ?? Substitute.For<IAccountSessionStates>(),
        kiosk ?? Substitute.For<IKioskContext>(),
        key ?? Substitute.For<IApiKeySessionContext>(),
        clock,
        NullLogger<SignOutEverywhereService>.Instance);

    private sealed class RootNavigation : NavigationManager
    {
        public RootNavigation() => Initialize("http://localhost/", "http://localhost/profile");

        public List<string> WentTo { get; } = [];

        protected override void NavigateToCore(string uri, NavigationOptions options) => WentTo.Add(uri);
    }
}
