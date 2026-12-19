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
        await browser.GetAsync("/account/external?provider=github&remember=1");
        Assert.Null(browser.Cookie("bw_login_method"));

        var refused = await browser.PostFormAsync("/account/external", new Dictionary<string, string>
        {
            ["provider"] = "github",
            ["remember"] = "1",
        });
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Null(browser.Cookie("bw_login_method"));

        var chosen = await browser.PostFormAsync("/account/external", new Dictionary<string, string>
        {
            ["provider"] = "github",
            ["remember"] = "1",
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
    }

    private async Task RememberGitHubAsync()
    {
        await browser.PostFormAsync("/account/external", new Dictionary<string, string>
        {
            ["provider"] = "github",
            ["remember"] = "1",
            ["__RequestVerificationToken"] = await browser.AntiforgeryTokenAsync(),
        });
        Assert.Equal("github", browser.Cookie("bw_login_method"));
    }
}
