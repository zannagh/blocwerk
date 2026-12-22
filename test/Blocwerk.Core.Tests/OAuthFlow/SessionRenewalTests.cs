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
