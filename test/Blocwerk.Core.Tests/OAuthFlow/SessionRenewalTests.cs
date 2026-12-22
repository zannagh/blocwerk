// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Services;

namespace Blocwerk.Core.Tests.OAuthFlow;

/// <summary>The browser that set a new password stays signed in, through the real cookie handler; its ticket helps nobody else.</summary>
public sealed class SessionRenewalTests : IAsyncLifetime
{
    private const string SessionCookie = ".AspNetCore.Cookies";
    private OAuthFlowTestHost host = null!;
    private TestBrowser here = null!;
    private TestBrowser there = null!;
    private string me = null!;

    public async Task InitializeAsync()
    {
        host = await OAuthFlowTestHost.StartAsync();
        here = host.NewBrowser();
        there = host.NewBrowser();
        me = await here.SignInAsync(host, "github", "me");
        host.Clock.Advance(TimeSpan.FromMilliseconds(5));
        await there.SignInAsync(host, "github", "me");
    }

    public async Task DisposeAsync()
    {
        here.Dispose();
        there.Dispose();
        await host.DisposeAsync();
    }

    [Fact]
    public async Task TheBrowserThatDidIt_StaysSignedIn_AndTheOthersDoNot()
    {
        var before = here.Cookie(SessionCookie);
        var expires = here.CookieExpires(SessionCookie);
        var renew = await EndOthersAsync();
        host.Clock.Advance(TimeSpan.FromSeconds(1));

        Assert.Equal("/profile?tab=account&saved=password", await LeadsToAsync(here, renew));

        Assert.NotEqual(before, here.Cookie(SessionCookie));
        Assert.Equal(expires, here.CookieExpires(SessionCookie), TimeSpan.FromMinutes(1));
        host.Clock.Advance(TimeSpan.FromMinutes(5));
        Assert.Equal(me, await here.WhoAmIAsync());
        Assert.Equal("anonymous", await there.WhoAmIAsync());

        // The page loaded again: nothing is left to renew, and the session goes on.
        Assert.Equal("/profile?tab=account", await LeadsToAsync(here, renew));
        Assert.Equal(me, await here.WhoAmIAsync());
    }

    // A page is never alone: a photo, a file or a second tab asks with the old cookie after the sessions ended and before
    // the new cookie is there.
    [Fact]
    public async Task AnotherRequestInBetween_IsRefused_AndDoesNotCostTheSession()
    {
        var old = here.Cookie(SessionCookie);
        var renew = await EndOthersAsync();

        var between = await here.GetAsync(OAuthFlowTestHost.HasSessionPath);
        host.Clock.Advance(TimeSpan.FromMilliseconds(5));

        Assert.Equal("no", await between.Content.ReadAsStringAsync());
        Assert.Equal(old, here.Cookie(SessionCookie));
        Assert.False(here.HasCookieStartingWith(SignOutReason.MarkerCookie));
        Assert.Equal("/profile?tab=account&saved=password", await LeadsToAsync(here, renew));
        Assert.Equal(me, await here.WhoAmIAsync());
    }

    [Fact]
    public async Task AnAnswerThatComesAfterTheNewCookie_DoesNotDeleteIt()
    {
        var old = here.Cookie(SessionCookie);
        Assert.Equal("/profile?tab=account&saved=password", await LeadsToAsync(here, await EndOthersAsync()));

        using var late = new HttpRequestMessage(HttpMethod.Get, OAuthFlowTestHost.HasSessionPath);
        late.Headers.Add("Cookie", $"{SessionCookie}={old}");
        using var stranger = host.NewBrowser();
        var answer = await stranger.SendAsync(late);

        Assert.Equal("no", await answer.Content.ReadAsStringAsync());
        Assert.False(answer.Headers.Contains("Set-Cookie"));
    }

    [Fact]
    public async Task TheOtherBrowsersCookie_IsDeletedAtOnce()
    {
        await EndOthersAsync();

        Assert.Equal("no", await (await there.GetAsync(OAuthFlowTestHost.HasSessionPath)).Content.ReadAsStringAsync());

        Assert.False(there.HasCookieStartingWith(SessionCookie));
        Assert.True(there.HasCookieStartingWith(SignOutReason.MarkerCookie));
    }

    [Theory]
    [InlineData("another browser of the same person")]
    [InlineData("a browser that is not signed in")]
    [InlineData("too late")]
    [InlineData("signed out everywhere since")]
    [InlineData("another path")]
    [InlineData("a made-up ticket")]
    public async Task ATicket_WorksForItsOwnSessionOnly_AndNotForLong(string what)
    {
        var renew = await EndOthersAsync();
        using var stranger = host.NewBrowser();
        var browser = what switch
        {
            "another browser of the same person" => there,
            "a browser that is not signed in" => stranger,
            _ => here,
        };
        host.Clock.Advance(what == "too late" ? SessionRenewal.Ttl : TimeSpan.FromSeconds(1));
        switch (what)
        {
            case "signed out everywhere since":
                await there.SignInAsync(host, "github", "me");
                host.Clock.Advance(TimeSpan.FromSeconds(1));
                (await there.GetAsync(OAuthFlowTestHost.EndEverywherePath)).EnsureSuccessStatusCode();
                host.Clock.Advance(TimeSpan.FromSeconds(1));
                break;
            case "another path":
                renew = renew.Replace(SessionRenewal.Path, OAuthFlowTestHost.HasSessionPath);
                break;
            case "a made-up ticket":
                renew = $"{SessionRenewal.Path}?ticket=1234";
                break;
        }

        await browser.GetAsync(renew);

        Assert.Equal("anonymous", await browser.WhoAmIAsync());
        host.Clock.Advance(SessionRenewal.Ttl);
        Assert.Equal("anonymous", await browser.WhoAmIAsync());
        Assert.False(browser.HasCookieStartingWith(SessionCookie));
    }

    private static async Task<string> LeadsToAsync(TestBrowser browser, string path) =>
        (await browser.GetAsync(path)).Headers.Location!.ToString();

    private async Task<string> EndOthersAsync()
    {
        host.Clock.Advance(TimeSpan.FromSeconds(1));
        return await (await here.GetAsync(OAuthFlowTestHost.EndOthersPath)).Content.ReadAsStringAsync();
    }
}
