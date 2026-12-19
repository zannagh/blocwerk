// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using NSubstitute;

namespace Blocwerk.Core.Tests.OAuthFlow;

/// <summary>
/// A round trip completes only in the browser that started it. Two browsers, two cookie jars: one person starts a
/// sign-in at a provider with their own identity and hands the returning URL to somebody else, whose browser must
/// neither link that identity to its account nor sign in as it.
/// </summary>
public sealed class OAuthRelayTests : IAsyncLifetime
{
    private OAuthFlowTestHost host = null!;
    private TestBrowser owner = null!;
    private TestBrowser other = null!;

    public async Task InitializeAsync()
    {
        host = await OAuthFlowTestHost.StartAsync();
        owner = host.NewBrowser();
        other = host.NewBrowser();
    }

    public async Task DisposeAsync()
    {
        owner.Dispose();
        other.Dispose();
        await host.DisposeAsync();
    }

    [Fact]
    public async Task ARelayedCallback_AfterAGetToTheLinkRoute_LinksNothingToTheSignedInBrowser()
    {
        var account = await owner.SignInAsync(host, "google", "owner-google");
        var (state, code) = await OtherStartsAndStopsAsync("github", "other-github");

        await owner.GetAsync("/account/link?provider=github");
        await owner.CompleteAsync(state, code);

        Assert.Null(await host.OwnerOfAsync("github", "other-github"));
        Assert.Equal(account, await owner.WhoAmIAsync());
        await host.Merges.DidNotReceiveWithAnyArgs().MergeUsersAsync(default, default);
    }

    [Fact]
    public async Task ARelayedCallback_WhileTheBrowserLinksThatProviderItself_LinksNothing()
    {
        var account = await owner.SignInAsync(host, "google", "owner-google");
        var (state, code) = await OtherStartsAndStopsAsync("github", "other-github");

        await owner.BeginLinkAsync("github");
        var completed = await owner.CompleteAsync(state, code);

        Assert.Null(await host.OwnerOfAsync("github", "other-github"));
        Assert.Equal(account, await owner.WhoAmIAsync());
        Assert.DoesNotContain("link=linked", completed.Headers.Location?.ToString() ?? string.Empty);
    }

    [Fact]
    public async Task ARelayedCallback_SignsNoAnonymousBrowserIn()
    {
        var (state, code) = await OtherStartsAndStopsAsync("github", "other-github");

        await owner.CompleteAsync(state, code);

        Assert.Equal("anonymous", await owner.WhoAmIAsync());
    }

    [Fact]
    public async Task ARelayedCallback_DoesNotSwitchASignedInBrowserToTheOtherAccount()
    {
        var account = await owner.SignInAsync(host, "google", "owner-google");
        var (state, code) = await OtherStartsAndStopsAsync("github", "other-github");

        await owner.CompleteAsync(state, code);

        Assert.Equal(account, await owner.WhoAmIAsync());
    }

    [Fact]
    public async Task ARelayedCallback_IsRefusedEvenWhenTheBrowserHasARoundTripOfItsOwn()
    {
        var (state, code) = await OtherStartsAndStopsAsync("github", "other-github");
        await owner.BeginLoginAsync("github");

        await owner.CompleteAsync(state, code);

        Assert.Equal("anonymous", await owner.WhoAmIAsync());
    }

    [Theory]
    [InlineData("google")]
    [InlineData("github")]
    public async Task ALinkStartedForGitHub_DoesNotClaimAnotherRoundTripStartedAfterIt(string laterProvider)
    {
        var account = await owner.SignInAsync(host, "microsoft", "owner-microsoft");
        Assert.NotNull(await owner.BeginLinkAsync("github"));

        var state = await owner.BeginLoginAsync(laterProvider);
        var code = host.Providers.Issue(laterProvider, "someone-else");
        await owner.ReturnFromProviderAsync(state, code);
        var done = await owner.CompleteAsync(state, code);
        await owner.WhoAmIAsync();

        Assert.DoesNotContain("/profile?link=", done.Headers.Location?.ToString() ?? string.Empty);
        Assert.NotEqual(account, await host.OwnerOfAsync(laterProvider, "someone-else"));
    }

    [Fact]
    public async Task AForwardedHostPointingElsewhere_SendsNothingThere()
    {
        var state = await owner.BeginLoginAsync("github");
        var code = host.Providers.Issue("github", "owner-github");
        await owner.ReturnFromProviderAsync(state, code);

        var request = new HttpRequestMessage(
            HttpMethod.Get,
            $"/account/callback?state={Uri.EscapeDataString(state)}&code={Uri.EscapeDataString(code)}");
        request.Headers.Add("X-Forwarded-Host", "evil.example");
        var done = await owner.SendAsync(request);

        Assert.Equal("/walls", done.Headers.Location?.ToString());
        host.OutboundHttp.DidNotReceiveWithAnyArgs().CreateClient(default!);
        Assert.Equal(["github"], host.Providers.SecretsSentTo);
    }

    [Fact]
    public async Task AGetToTheLinkRoute_DoesNothing()
    {
        await owner.SignInAsync(host, "google", "owner-google");

        var response = await owner.GetAsync("/account/link?provider=github");

        Assert.False(owner.HasCookieStartingWith("bw_link_intent"));
        Assert.DoesNotContain("github.com", response.Headers.Location?.ToString() ?? string.Empty);
    }

    [Fact]
    public async Task ALinkPostWithoutTheAntiforgeryToken_IsRefused()
    {
        await owner.SignInAsync(host, "google", "owner-google");

        var response = await owner.PostFormAsync("/account/link", new Dictionary<string, string> { ["provider"] = "github" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.False(owner.HasCookieStartingWith("bw_link_intent"));
    }

    [Fact]
    public async Task ACompletedRoundTrip_CannotBeCompletedAgain()
    {
        var state = await owner.BeginLoginAsync("github");
        var code = host.Providers.Issue("github", "owner-github");
        await owner.ReturnFromProviderAsync(state, code);
        await owner.CompleteAsync(state, code);
        var account = await owner.WhoAmIAsync();

        var (_, otherCode) = await OtherStartsAndStopsAsync("github", "other-github");
        await owner.CompleteAsync(state, otherCode);

        Assert.Equal(account, await owner.WhoAmIAsync());
        Assert.Null(await host.OwnerOfAsync("github", "other-github"));
    }

    [Fact]
    public async Task ABrowserRoundTripsCode_IsNotRedeemableAtTheTokenEndpoint()
    {
        var (_, code) = await OtherStartsAndStopsAsync("github", "other-github");

        var response = await owner.PostFormAsync("/token", new Dictionary<string, string>
        {
            ["grant_type"] = "authorization_code",
            ["code"] = code,
            ["client_id"] = "x",
            ["client_secret"] = "x",
            ["redirect_uri"] = "x",
            ["code_verifier"] = string.Empty,
        });

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Empty(host.Providers.SecretsSentTo);
    }

    [Fact]
    public async Task ACode_CompletesOnlyTheRoundTripItCameBackOn()
    {
        var first = await owner.BeginLoginAsync("github");
        var second = await owner.BeginLoginAsync("github");
        var code = host.Providers.Issue("github", "owner-github");
        await owner.ReturnFromProviderAsync(first, code);

        var done = await owner.CompleteAsync(second, code);

        Assert.Equal("/account/login?error=auth_failed&keep=0", done.Headers.Location?.ToString());
        Assert.Equal("anonymous", await owner.WhoAmIAsync());
    }

    /// <summary>
    /// The other person starts a sign-in, consents at the provider with their own identity, and stops at the
    /// <c>/signing-in</c> URL instead of following it: its state and code are what gets relayed.
    /// </summary>
    private async Task<(string State, string Code)> OtherStartsAndStopsAsync(string provider, string subject)
    {
        var state = await other.BeginLoginAsync(provider);
        var code = host.Providers.Issue(provider, subject);
        await other.ReturnFromProviderAsync(state, code);
        return (state, code);
    }
}
