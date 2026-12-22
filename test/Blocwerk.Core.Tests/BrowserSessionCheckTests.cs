// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using System.Security.Claims;
using Blocwerk.Authentication.Kiosk;
using Blocwerk.Authentication.Services;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.OAuthFlow;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Blocwerk.Core.Tests;

/// <summary>Which browser sessions still count, for every kind of cookie the app has handed out.</summary>
public sealed class BrowserSessionCheckTests : IDisposable
{
    private readonly WallTestHarness h = new();
    private readonly ManualClock clock = new(DateTimeOffset.UtcNow);
    private readonly AccountSessionStates states;
    private readonly BrowserSessionCheck check;

    public BrowserSessionCheckTests()
    {
        states = new AccountSessionStates(h.RootContextFactory, clock);
        check = Check(states);
    }

    public void Dispose() => h.Dispose();

    /// <summary>Nobody is signed out by the update: a cookie from before it has no time, and that matters only once the button is pressed.</summary>
    [Fact]
    public async Task ACookieFromBeforeTheUpdate_CountsUntilTheButtonIsPressed()
    {
        await h.SeedWallAsync();
        var old = Session(h.Owner.Id, started: null);

        Assert.Equal(BrowserSessionVerdict.Live, await check.JudgeAsync(old));
        await EndAsync(h.Owner.Id, clock.GetUtcNow());
        Assert.Equal(BrowserSessionVerdict.Ended, await check.JudgeAsync(old));
    }

    [Theory]
    [InlineData(-1, BrowserSessionVerdict.Ended)]
    [InlineData(0, BrowserSessionVerdict.Ended)]
    [InlineData(1, BrowserSessionVerdict.Live)]
    public async Task ASessionCounts_WhenItBeganAfterTheButton(int milliseconds, BrowserSessionVerdict expected)
    {
        await h.SeedWallAsync();
        var ended = DateTimeOffset.FromUnixTimeMilliseconds(clock.GetUtcNow().ToUnixTimeMilliseconds());
        await EndAsync(h.Owner.Id, ended);

        Assert.Equal(expected, await check.JudgeAsync(Session(h.Owner.Id, ended.AddMilliseconds(milliseconds))));
    }

    /// <summary>A provider's cookie names the provider's person, and an old account is known by its identifier only.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ACookieWithoutAnAccountId_IsJudgedByTheAccountItBelongsTo(bool linked)
    {
        await h.SeedWallAsync();
        var session = new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim(ClaimTypes.NameIdentifier, "4711"), new Claim(ClaimTypes.Name, "ada"), new Claim("provider", "github")],
            CookieAuthenticationDefaults.AuthenticationScheme));
        Assert.Equal(BrowserSessionVerdict.Live, await check.JudgeAsync(session));

        // Not finding it was not remembered: the account created since is found at once.
        await using (var db = h.CreateContext())
        {
            var user = new User { Identifier = linked ? "somebody" : ((ClaimsIdentity)session.Identity!).ToUserIdentifier(), DisplayName = "Ada", SessionsEndedAt = clock.GetUtcNow() };
            db.Add(user);
            if (linked)
            {
                db.Add(new UserIdentity { UserId = user.Id, Provider = "github", ProviderUserId = "4711" });
            }

            await db.SaveChangesAsync();
        }

        Assert.Equal(BrowserSessionVerdict.Ended, await check.JudgeAsync(session));
    }

    [Theory]
    [InlineData("suspended")]
    [InlineData("deleted")]
    [InlineData("missing")]
    public async Task AnAccountNobodyMaySignInTo_HasNoSessions(string what)
    {
        await h.SeedWallAsync();
        await using (var db = h.CreateContext())
        {
            await db.Users.Where(u => u.Id == h.Owner.Id && what == "suspended").ExecuteUpdateAsync(s => s.SetProperty(u => u.SuspendedAt, clock.GetUtcNow()));
            await db.Users.Where(u => u.Id == h.Owner.Id && what == "deleted").ExecuteUpdateAsync(s => s.SetProperty(u => u.DeletedAt, clock.GetUtcNow()));
        }

        var id = what == "missing" ? Guid.NewGuid() : h.Owner.Id;
        Assert.Equal(BrowserSessionVerdict.AccountGone, await check.JudgeAsync(Session(id, clock.GetUtcNow())));
    }

    [Fact]
    public async Task WhenTheDatabaseDoesNotAnswer_TheSessionStays_AndTheNextRequestAsksAgain()
    {
        await h.SeedWallAsync();
        await EndAsync(h.Owner.Id, clock.GetUtcNow());
        var away = Substitute.For<IAccountSessionStates>();
        away.OfAsync(h.Owner.Id, Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("away"));
        var session = Session(h.Owner.Id, clock.GetUtcNow().AddMinutes(-5));
        var tested = Check(away);

        Assert.Equal(BrowserSessionVerdict.Live, await tested.JudgeAsync(session));
        away.OfAsync(h.Owner.Id, Arg.Any<CancellationToken>()).Returns(call => states.OfAsync(call.Arg<Guid>()));
        Assert.Equal(BrowserSessionVerdict.Ended, await tested.JudgeAsync(session));
    }

    [Fact]
    public async Task AnAnswerIsKeptForHalfAMinute_UnlessItIsForgotten()
    {
        await h.SeedWallAsync();
        var session = Session(h.Owner.Id, clock.GetUtcNow().AddMinutes(-5));
        Assert.Equal(BrowserSessionVerdict.Live, await check.JudgeAsync(session));

        await EndAsync(h.Owner.Id, clock.GetUtcNow(), forget: false);
        Assert.Equal(BrowserSessionVerdict.Live, await check.JudgeAsync(session));
        clock.Advance(AccountSessionStates.Kept + TimeSpan.FromSeconds(1));
        Assert.Equal(BrowserSessionVerdict.Ended, await check.JudgeAsync(session));
    }

    /// <summary>The request runs on after its browser hung up, so hanging up at once must not save an ended session.</summary>
    [Fact]
    public async Task ARequestBrokenOffAtOnce_IsStillRefused_WhenItsSessionWasEnded()
    {
        await h.SeedWallAsync();
        await EndAsync(h.Owner.Id, clock.GetUtcNow());
        var options = new CookieAuthenticationOptions();
        BrowserSessionValidator.Configure(options);
        var http = new DefaultHttpContext
        {
            RequestAborted = new CancellationToken(canceled: true),
            RequestServices = new ServiceCollection()
                .AddSingleton(check)
                .AddSingleton(new SessionRenewal(Substitute.For<IAccountSessionStates>(), TimeProvider.System))
                .AddSingleton(Substitute.For<IAuthenticationService>())
                .BuildServiceProvider(),
        };
        var scheme = new AuthenticationScheme(CookieAuthenticationDefaults.AuthenticationScheme, null, typeof(CookieAuthenticationHandler));
        var ticket = new AuthenticationTicket(Session(h.Owner.Id, clock.GetUtcNow().AddMinutes(-5)), scheme.Name);
        var context = new CookieValidatePrincipalContext(http, scheme, options, ticket);

        await options.Events.OnValidatePrincipal(context);

        Assert.Null(context.Principal);
    }

    /// <summary>The tablet rewrites its cookie every few minutes; the session is as old as before.</summary>
    [Fact]
    public void ACookieTheTabletRenews_KeepsTheTimeTheSessionBegan()
    {
        var began = clock.GetUtcNow();
        var renewed = KioskSessionValidator.WithLastSeen(Session(Guid.NewGuid(), began), began.AddMinutes(10));

        Assert.True(BrowserSessionStart.IsAfter(renewed, began.AddMilliseconds(-1)));
        Assert.False(BrowserSessionStart.IsAfter(renewed, began));
    }

    private static ClaimsPrincipal Session(Guid userId, DateTimeOffset? started)
    {
        var claims = new List<Claim> { new("uid", userId.ToString()) };
        if (started is { } at)
        {
            claims.Add(new Claim(BrowserSessionStart.ClaimType, at.ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture)));
        }

        return new ClaimsPrincipal(new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme));
    }

    private BrowserSessionCheck Check(IAccountSessionStates of) => new(of, h.RootContextFactory, clock, NullLogger<BrowserSessionCheck>.Instance);

    private async Task EndAsync(Guid userId, DateTimeOffset at, bool forget = true)
    {
        await using var db = h.CreateContext();
        await db.Users.Where(u => u.Id == userId).ExecuteUpdateAsync(s => s.SetProperty(u => u.SessionsEndedAt, at));
        if (forget)
        {
            states.Forget(userId);
        }
    }
}
