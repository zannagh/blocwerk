// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using Blocwerk.Authentication.Services;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests.OAuthFlow;

/// <summary>"Sign out everywhere" through the real cookie handler and the real sign-in, with one jar per browser.</summary>
public sealed class SignOutEverywhereTests : IAsyncLifetime
{
    private OAuthFlowTestHost host = null!;
    private TestBrowser here = null!;
    private TestBrowser there = null!;

    public async Task InitializeAsync()
    {
        host = await OAuthFlowTestHost.StartAsync();
        here = host.NewBrowser();
        there = host.NewBrowser();
    }

    public async Task DisposeAsync()
    {
        here.Dispose();
        there.Dispose();
        await host.DisposeAsync();
    }

    [Fact]
    public async Task TheButton_EndsEveryBrowserOfThePerson_AndNobodyElses_AndEachCanSignInAgain()
    {
        using var stranger = host.NewBrowser();
        var me = await here.SignInAsync(host, "github", "me");
        Assert.Equal(me, await there.SignInAsync(host, "github", "me"));
        var other = await stranger.SignInAsync(host, "github", "other");

        await EndAsync();

        Assert.Equal("anonymous", await here.WhoAmIAsync());
        Assert.Equal("anonymous", await there.WhoAmIAsync());
        Assert.Equal(other, await stranger.WhoAmIAsync());

        // A millisecond later is a new session, also within the same second.
        host.Clock.Advance(TimeSpan.FromMilliseconds(1));
        Assert.Equal(me, await there.SignInAsync(host, "github", "me"));
        host.Clock.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(me, await there.WhoAmIAsync());
        Assert.Equal("anonymous", await here.WhoAmIAsync());
    }

    /// <summary>The cookie itself is refused: also where nothing asks who the person is.</summary>
    [Fact]
    public async Task AnEndedSession_IsRefused_WhereTheAccountIsNeverLoaded()
    {
        await here.SignInAsync(host, "github", "me");
        await there.SignInAsync(host, "github", "me");
        Assert.Equal("yes", await HasSessionAsync(there));

        await EndAsync();

        Assert.Equal("no", await HasSessionAsync(there));
        Assert.False(there.HasCookieStartingWith(".AspNetCore.Cookies"));
    }

    /// <summary>The provider would sign the browser in again without a click, so the page to choose from is shown.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ARefusedBrowser_IsNotSentStraightBackToItsProvider(bool loginPageIsItsFirstRequest)
    {
        await here.SignInAsync(host, "github", "me");
        await RememberAsync(there, "github");
        await there.SignInAsync(host, "github", "me");
        Assert.StartsWith("/account/external", await LoginLeadsToAsync(there));

        await EndAsync();
        if (!loginPageIsItsFirstRequest)
        {
            await there.WhoAmIAsync();
        }

        Assert.StartsWith("/oauth-select", await LoginLeadsToAsync(there));
        Assert.StartsWith("/oauth-select", await LoginLeadsToAsync(there));
    }

    /// <summary>A tab from before is led to the signed-out page; the newer session of its browser is not its own to end.</summary>
    [Fact]
    public async Task AnOldTab_DoesNotEndTheSessionTheBrowserBeganSince()
    {
        const string leave = "/account/logout?ended=true";
        var me = await here.SignInAsync(host, "github", "me");
        await there.SignInAsync(host, "github", "me");
        await EndAsync();
        host.Clock.Advance(TimeSpan.FromSeconds(1));
        await here.SignInAsync(host, "github", "me");

        Assert.Equal("/", (await here.GetAsync(leave)).Headers.Location?.ToString());
        Assert.Equal(me, await here.WhoAmIAsync());
        Assert.Equal(HttpStatusCode.OK, (await there.GetAsync(leave)).StatusCode);
        Assert.Equal("anonymous", await there.WhoAmIAsync());
    }

    /// <summary>Its cookie is there before its account: not finding the account must not refuse it.</summary>
    [Fact]
    public async Task SomebodyNew_SignsUpWithAProvider_AndStaysIn()
    {
        var state = await here.BeginLoginAsync("google");
        var code = host.Providers.Issue("google", "new");
        await here.ReturnFromProviderAsync(state, code);
        await here.CompleteAsync(state, code);

        Assert.Equal("yes", await HasSessionAsync(here));
        var account = await here.WhoAmIAsync();
        host.Clock.Advance(TimeSpan.FromMinutes(1));

        Assert.NotEqual("anonymous", account);
        Assert.Equal(account, await here.WhoAmIAsync());
    }

    [Fact]
    public async Task ASuspendedAccount_LosesItsSessions_WithinTheHalfMinuteAnAnswerIsKept()
    {
        var me = Guid.Parse(await here.SignInAsync(host, "github", "me"));
        await using (var db = host.Db.CreateDbContext())
        {
            await db.Users.Where(u => u.Id == me).ExecuteUpdateAsync(s => s.SetProperty(u => u.SuspendedAt, DateTimeOffset.UtcNow));
        }

        host.Clock.Advance(TimeSpan.FromSeconds(31));

        Assert.Equal("no", await HasSessionAsync(here));
    }

    /// <summary>The joined account was signed out everywhere after this session began, and the surviving one takes that over.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task JoiningAnAccount_ThatWasSignedOutLater_LeadsToTheSignedOutPage_NotToAnError(bool endedLater)
    {
        var me = Guid.Parse(await here.SignInAsync(host, "github", "me"));
        await there.SignInAsync(host, "google", "second");
        host.Merges.MergeUsersAsync(Arg.Any<Guid>(), me).Returns(async _ =>
        {
            // What the real merge leaves behind (SignOutEverywhereServiceTests).
            await using var db = host.Db.CreateDbContext();
            var ended = host.Clock.GetUtcNow().AddSeconds(endedLater ? 1 : -60);
            await db.Users.Where(u => u.Id == me).ExecuteUpdateAsync(s => s.SetProperty(u => u.SessionsEndedAt, ended));
            host.SessionStates.Forget(me);
        });
        var state = await here.BeginLinkAsync("google");
        var code = host.Providers.Issue("google", "second");
        await here.ReturnFromProviderAsync(state!, code);
        host.Clock.Advance(TimeSpan.FromSeconds(31));

        var target = (await here.CompleteAsync(state!, code)).Headers.Location!.ToString();

        if (!endedLater)
        {
            Assert.Equal("/profile?link=merged", target);
            return;
        }

        Assert.StartsWith("/account/logout?", target);
        Assert.Equal(HttpStatusCode.OK, (await here.GetAsync(target)).StatusCode);
        Assert.Equal("anonymous", await here.WhoAmIAsync());
    }

    private static async Task<string> HasSessionAsync(TestBrowser browser) =>
        await (await browser.GetAsync(OAuthFlowTestHost.HasSessionPath)).Content.ReadAsStringAsync();

    private static async Task<string> LoginLeadsToAsync(TestBrowser browser) =>
        (await browser.GetAsync("/account/login")).Headers.Location!.ToString();

    private static async Task RememberAsync(TestBrowser browser, string provider)
    {
        await browser.PostFormAsync("/account/external", new Dictionary<string, string>
        {
            ["provider"] = provider,
            ["keepSignedIn"] = "true",
            ["__RequestVerificationToken"] = await browser.AntiforgeryTokenAsync(),
        });
        Assert.Equal(provider, browser.Cookie(BrowserSessionValidator.RememberedMethodCookie));
    }

    private async Task EndAsync()
    {
        host.Clock.Advance(TimeSpan.FromSeconds(1));
        (await here.GetAsync(OAuthFlowTestHost.EndEverywherePath)).EnsureSuccessStatusCode();
    }
}
