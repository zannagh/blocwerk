// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.SecondFactor;

namespace Blocwerk.Core.Tests.OAuthFlow;

/// <summary>Sign-in and account linking still work end to end, for each of GitHub, Google and Microsoft.</summary>
public sealed class OAuthRoundTripTests : IAsyncLifetime
{
    private OAuthFlowTestHost host = null!;
    private TestBrowser browser = null!;

    public async Task InitializeAsync()
    {
        host = await OAuthFlowTestHost.StartAsync();
        browser = host.NewBrowser();
    }

    public async Task DisposeAsync()
    {
        browser.Dispose();
        await host.DisposeAsync();
    }

    [Theory]
    [InlineData("github")]
    [InlineData("google")]
    [InlineData("microsoft")]
    public async Task SigningIn_OpensTheAccountOfThatIdentity(string provider)
    {
        var account = await browser.SignInAsync(host, provider, $"{provider}-subject");

        Assert.NotEqual("anonymous", account);
        Assert.Equal(account, await host.OwnerOfAsync(provider, $"{provider}-subject"));
    }

    /// <summary>A provider's sign-in asks for no code, but its owner hears what happened to two-factor all the same.</summary>
    [Fact]
    public async Task SigningIn_GoesByWayOfTheTwoFactorNotice()
    {
        var account = Guid.Parse(await browser.SignInAsync(host, "github", "me"));
        await using (var db = host.Db.CreateDbContext())
        {
            await SecondFactorRows.NoteAsync(db, account, SecondFactorEvent.SwitchedOff, DateTimeOffset.UtcNow);
        }

        var state = await browser.BeginLoginAsync("github");
        var code = host.Providers.Issue("github", "me");
        await browser.ReturnFromProviderAsync(state, code);
        var done = await browser.CompleteAsync(state, code);

        Assert.Equal("/account/sign-in-notice?returnUrl=%2Fwalls", done.Headers.Location?.ToString());
    }

    [Theory]
    [InlineData("github", "google")]
    [InlineData("google", "microsoft")]
    [InlineData("microsoft", "github")]
    public async Task Linking_AttachesTheIdentityToTheSignedInAccount(string provider, string signedInWith)
    {
        var account = await browser.SignInAsync(host, signedInWith, "me");

        var state = await browser.BeginLinkAsync(provider);
        Assert.NotNull(state);
        var code = host.Providers.Issue(provider, $"{provider}-me");
        await browser.ReturnFromProviderAsync(state, code);
        var done = await browser.CompleteAsync(state, code);

        Assert.Equal("/profile?link=linked", done.Headers.Location?.ToString());
        Assert.Equal(account, await host.OwnerOfAsync(provider, $"{provider}-me"));
        Assert.Equal(account, await browser.WhoAmIAsync());
    }

    [Fact]
    public async Task TwoRoundTripsInTwoTabs_EachCompleteInTheirOwnTab()
    {
        var first = await browser.BeginLoginAsync("github");
        var second = await browser.BeginLoginAsync("google");
        var firstCode = host.Providers.Issue("github", "tabs-github");
        var secondCode = host.Providers.Issue("google", "tabs-google");
        await browser.ReturnFromProviderAsync(first, firstCode);
        await browser.ReturnFromProviderAsync(second, secondCode);

        Assert.Equal("/walls", (await browser.CompleteAsync(first, firstCode)).Headers.Location?.ToString());
        Assert.Equal("/walls", (await browser.CompleteAsync(second, secondCode)).Headers.Location?.ToString());
    }

    [Fact]
    public async Task TwoLinksStartedInTwoTabs_EachLinkTheirOwnProvider()
    {
        var account = await browser.SignInAsync(host, "microsoft", "me");
        var github = await browser.BeginLinkAsync("github");
        var google = await browser.BeginLinkAsync("google");
        var githubCode = host.Providers.Issue("github", "github-me");
        var googleCode = host.Providers.Issue("google", "google-me");
        await browser.ReturnFromProviderAsync(github!, githubCode);
        await browser.ReturnFromProviderAsync(google!, googleCode);

        Assert.Equal("/profile?link=linked", (await browser.CompleteAsync(github!, githubCode)).Headers.Location?.ToString());
        Assert.Equal("/profile?link=linked", (await browser.CompleteAsync(google!, googleCode)).Headers.Location?.ToString());
        Assert.Equal(account, await host.OwnerOfAsync("github", "github-me"));
        Assert.Equal(account, await host.OwnerOfAsync("google", "google-me"));
    }

    [Fact]
    public async Task AStepUp_WithTheAccountsOwnIdentity_HandsBackATicket()
    {
        await browser.SignInAsync(host, "github", "me");

        var token = await browser.AntiforgeryTokenAsync();
        var start = await browser.PostFormAsync("/account/reauth", new Dictionary<string, string>
        {
            ["provider"] = "github",
            ["__RequestVerificationToken"] = token,
        });
        var state = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(start.Headers.Location!.Query)["state"].ToString();
        var code = host.Providers.Issue("github", "me");
        await browser.ReturnFromProviderAsync(state, code);
        var done = await browser.CompleteAsync(state, code);

        Assert.StartsWith("/settings/delete-account?reauth=", done.Headers.Location?.ToString());
    }

    [Fact]
    public async Task ACancelAtTheProvider_SendsTheBrowserBackToTheSignInPage()
    {
        var state = await browser.BeginLoginAsync("github");

        var done = await browser.CompleteAsync(state, string.Empty);

        Assert.Equal("/account/login?error=cancelled&keep=0", done.Headers.Location?.ToString());
        Assert.Equal("anonymous", await browser.WhoAmIAsync());
    }
}
