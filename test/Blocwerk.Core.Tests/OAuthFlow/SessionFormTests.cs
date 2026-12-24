// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;

namespace Blocwerk.Core.Tests.OAuthFlow;

/// <summary>
/// Signing out and the "remember my sign-in method" choice are form POSTs with an antiforgery token: a navigation from
/// a third-party page can do neither. Server-started sign-outs navigate with a ticket for their own session.
/// </summary>
public sealed class SessionFormTests : IAsyncLifetime
{
    private OAuthFlowTestHost host = null!;
    private TestBrowser browser = null!;
    private TestBrowser other = null!;

    public async Task InitializeAsync()
    {
        host = await OAuthFlowTestHost.StartAsync();
        browser = host.NewBrowser();
        other = host.NewBrowser();
    }

    public async Task DisposeAsync()
    {
        browser.Dispose();
        other.Dispose();
        await host.DisposeAsync();
    }

    [Fact]
    public async Task TheLogoutForm_SignsOut()
    {
        await browser.SignInAsync(host, "github", "me");

        var response = await browser.PostFormAsync("/account/logout", new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = await browser.AntiforgeryTokenAsync(),
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("anonymous", await browser.WhoAmIAsync());
    }

    [Fact]
    public async Task ALogoutPostWithoutTheToken_OrABareGet_OnlyAsks()
    {
        var account = await browser.SignInAsync(host, "github", "me");

        var post = await browser.PostFormAsync("/account/logout", new Dictionary<string, string>());
        var get = await browser.GetAsync("/account/logout");

        Assert.Contains("id=\"confirm-sign-out\"", await post.Content.ReadAsStringAsync());
        Assert.Contains("id=\"confirm-sign-out\"", await get.Content.ReadAsStringAsync());
        Assert.Equal(account, await browser.WhoAmIAsync());
    }

    [Fact]
    public async Task ALogoutAfterTheSessionIsGone_StillClearsTheDevice()
    {
        await RememberGitHubAsync();

        var response = await browser.PostFormAsync("/account/logout", new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = "minted-for-a-session-that-has-expired",
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Null(browser.Cookie("bw_login_method"));
    }

    [Fact]
    public async Task AGetWithATicketForThisAccount_SignsOut_ButOneForAnotherAccountDoesNot()
    {
        var account = await browser.SignInAsync(host, "github", "me");
        await other.SignInAsync(host, "google", "someone-else");
        var othersPath = await other.LogoutPathAsync();

        await browser.GetAsync(othersPath);
        Assert.Equal(account, await browser.WhoAmIAsync());

        await browser.GetAsync(await browser.LogoutPathAsync());
        Assert.Equal("anonymous", await browser.WhoAmIAsync());
    }

    [Fact]
    public async Task AGetToExternal_LeavesAnExistingChoiceAlone()
    {
        await RememberGitHubAsync();

        await browser.GetAsync("/account/external?provider=github&remember=0");

        Assert.Equal("github", browser.Cookie("bw_login_method"));
    }

    [Fact]
    public async Task TheRememberChoice_IsSetByTheFormOnly()
    {
        await browser.GetAsync("/account/external?provider=github&keepSignedIn=true");
        Assert.Null(browser.Cookie("bw_login_method"));

        var refused = await browser.PostFormAsync("/account/external", new Dictionary<string, string>
        {
            ["provider"] = "github",
            ["keepSignedIn"] = "true",
        });
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Null(browser.Cookie("bw_login_method"));

        var chosen = await browser.PostFormAsync("/account/external", new Dictionary<string, string>
        {
            ["provider"] = "github",
            ["keepSignedIn"] = "true",
            ["__RequestVerificationToken"] = await browser.AntiforgeryTokenAsync(),
        });
        Assert.StartsWith("https://github.com/", chosen.Headers.Location?.ToString());
        Assert.Equal("github", browser.Cookie("bw_login_method"));
    }

    [Theory]
    [InlineData("github", true)]
    [InlineData("github", false)]
    [InlineData("google", true)]
    [InlineData("google", false)]
    [InlineData("microsoft", true)]
    [InlineData("microsoft", false)]
    public async Task ProviderCookieFollowsTheFormChoice(string provider, bool keep)
    {
        await RememberGitHubAsync();
        browser.SetCookie("blocwerk-returning", "1"); // both from an earlier version, which set them without the tick
        browser.SetCookie("bw_method_counts", "github:2");
        var fields = new Dictionary<string, string>
        {
            ["provider"] = provider,
            ["__RequestVerificationToken"] = await browser.AntiforgeryTokenAsync(),
        };
        if (keep)
        {
            fields["keepSignedIn"] = "true";
        }

        var start = await browser.PostFormAsync("/account/external", fields);
        var state = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(start.Headers.Location!.Query)["state"].ToString();
        var code = host.Providers.Issue(provider, "1234");
        await browser.ReturnFromProviderAsync(state, code);
        var done = await browser.CompleteAsync(state, code);
        var cookie = Assert.Single(done.Headers.GetValues("Set-Cookie"), c => c.StartsWith(".AspNetCore.Cookies=", StringComparison.Ordinal));
        Assert.Equal(keep, cookie.Contains("expires=", StringComparison.OrdinalIgnoreCase));
        Assert.Equal(keep ? provider : null, browser.Cookie("bw_login_method"));
        Assert.Equal(keep ? "1" : null, browser.Cookie("blocwerk-returning"));
        Assert.Null(browser.Cookie("bw_method_counts"));
    }

    [Fact]
    public async Task AFirstSignInWithoutTheTick_LeavesNothingOfItselfBehind()
    {
        var state = await StartAsync("github", keep: false);
        var code = host.Providers.Issue("github", "1234");
        await browser.ReturnFromProviderAsync(state, code);
        await browser.CompleteAsync(state, code);

        Assert.NotEqual("anonymous", await browser.WhoAmIAsync());
        Assert.Null(browser.Cookie("bw_login_method"));
        Assert.Null(browser.Cookie("blocwerk-returning"));
    }

    /// <summary>A remembered provider signs in again with no form in between, so there is no tick to read.</summary>
    [Fact]
    public async Task ARememberedProviderSigningInByItself_KeepsTheEarlierChoice()
    {
        await RememberGitHubAsync();
        browser.SetCookie("blocwerk-returning", "1");
        var start = await browser.GetAsync("/account/external?provider=github");
        var state = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(start.Headers.Location!.Query)["state"].ToString();
        var code = host.Providers.Issue("github", "1234");
        await browser.ReturnFromProviderAsync(state, code);
        await browser.CompleteAsync(state, code);

        Assert.NotEqual("anonymous", await browser.WhoAmIAsync());
        Assert.Equal("github", browser.Cookie("bw_login_method"));
        Assert.Equal("1", browser.Cookie("blocwerk-returning"));
    }

    [Theory]
    [InlineData(true, "/account/login?error=cancelled")]
    [InlineData(false, "/account/login?error=cancelled&keep=0")]
    public async Task ACancelledProviderCarriesAnUntickedChoiceBackToTheSignInPage(bool keep, string expected)
    {
        var state = await StartAsync("github", keep);

        var done = await browser.CompleteAsync(state, string.Empty);

        Assert.Equal(expected, done.Headers.Location?.ToString());
        var back = await browser.GetAsync(done.Headers.Location!.ToString());
        Assert.Equal(keep ? "/oauth-select?error=cancelled" : "/oauth-select?error=cancelled&keep=0", back.Headers.Location?.ToString());
        Assert.Equal(keep ? "github" : null, browser.Cookie("bw_login_method"));
        Assert.Equal("anonymous", await browser.WhoAmIAsync());
    }

    // The round trip's cookie held the box's state. A browser without it (the provider step outlived the cookie) gets
    // the box back unticked, never a longer session than it may have asked for.
    [Theory]
    [InlineData("a-code", "/account/login?error=auth_failed&keep=0")]
    [InlineData("", "/account/login?error=cancelled&keep=0")]
    public async Task AReturnWithoutTheRoundTripsCookieUnticksTheBox(string code, string expected)
    {
        var state = await StartAsync("github", keep: false);

        var done = await other.CompleteAsync(state, code);

        Assert.Equal(expected, done.Headers.Location?.ToString());
        Assert.Equal("anonymous", await other.WhoAmIAsync());
    }

    [Theory]
    [InlineData("github")]
    [InlineData("google")]
    public async Task AFailedProviderCarriesAnUntickedChoiceBack(string provider)
    {
        var state = await StartAsync(provider, keep: false);

        var done = await browser.CompleteAsync(state, "a-code-the-provider-never-issued");

        Assert.EndsWith("&keep=0", done.Headers.Location?.ToString());
        Assert.StartsWith("/account/login?error=", done.Headers.Location?.ToString());
        Assert.Equal("anonymous", await browser.WhoAmIAsync());
    }

    private async Task<string> StartAsync(string provider, bool keep)
    {
        var fields = new Dictionary<string, string>
        {
            ["provider"] = provider,
            ["__RequestVerificationToken"] = await browser.AntiforgeryTokenAsync(),
        };
        if (keep)
        {
            fields["keepSignedIn"] = "true";
        }

        var start = await browser.PostFormAsync("/account/external", fields);
        return Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(start.Headers.Location!.Query)["state"].ToString();
    }

    private async Task RememberGitHubAsync()
    {
        await browser.PostFormAsync("/account/external", new Dictionary<string, string>
        {
            ["provider"] = "github",
            ["keepSignedIn"] = "true",
            ["__RequestVerificationToken"] = await browser.AntiforgeryTokenAsync(),
        });
        Assert.Equal("github", browser.Cookie("bw_login_method"));
    }
}
