// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Services;

namespace Blocwerk.Core.Tests.OAuthFlow;

/// <summary>
/// The moment between the end of the sessions and the new cookie: nothing the browser does by itself may cost the session,
/// and a sign-out by the person must hold, whichever answer comes last.
/// </summary>
public sealed class SessionRenewalMomentTests : IAsyncLifetime
{
    private const string SessionCookie = ".AspNetCore.Cookies";
    private const string Renewed = "/profile?tab=account&saved=password";
    private OAuthFlowTestHost host = null!;
    private TestBrowser here = null!;
    private TestBrowser there = null!;

    // Its jar takes the answers to requests that were sent with the old cookie and are still under way.
    private TestBrowser underWay = null!;
    private string me = null!;
    private string old = null!;

    public async Task InitializeAsync()
    {
        host = await OAuthFlowTestHost.StartAsync();
        here = host.NewBrowser();
        there = host.NewBrowser();
        underWay = host.NewBrowser();
        me = await here.SignInAsync(host, "github", "me");
        old = here.Cookie(SessionCookie)!;
        host.Clock.Advance(TimeSpan.FromMilliseconds(5));
        await there.SignInAsync(host, "github", "me");
        host.Clock.Advance(TimeSpan.FromSeconds(1));
    }

    public async Task DisposeAsync()
    {
        here.Dispose();
        there.Dispose();
        underWay.Dispose();
        await host.DisposeAsync();
    }

    [Fact]
    public async Task AnAnnouncedSession_IsRefused_AndKeepsItsCookieForAMinute()
    {
        await here.GetAsync(OAuthFlowTestHost.AnnouncePath);
        await there.GetAsync(OAuthFlowTestHost.EndEverywherePath);

        Assert.Equal("anonymous", await here.WhoAmIAsync());
        Assert.True(here.HasCookieStartingWith(SessionCookie));

        host.Clock.Advance(SessionRenewal.Ttl);
        Assert.Equal("anonymous", await here.WhoAmIAsync());
        Assert.False(here.HasCookieStartingWith(SessionCookie));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ASessionNobodyAnnounced_OrTakenBack_LosesItsCookieAtOnce(bool withdrawn)
    {
        if (withdrawn)
        {
            await WithdrawAsync(await AnnounceAsync());
        }

        await there.GetAsync(OAuthFlowTestHost.EndEverywherePath);

        Assert.Equal("anonymous", await here.WhoAmIAsync());
        Assert.False(here.HasCookieStartingWith(SessionCookie));
    }

    // Two tabs of one browser save at once, and the second one's save fails.
    [Fact]
    public async Task ATabThatTakesItsOwnBack_LeavesTheOtherOnesAnnouncement_WhileThatIsSaving()
    {
        var first = await AnnounceAsync();
        var second = await AnnounceAsync();

        await WithdrawAsync(second);
        await there.GetAsync(OAuthFlowTestHost.EndEverywherePath);
        Assert.Equal("anonymous", await here.WhoAmIAsync());
        Assert.True(here.HasCookieStartingWith(SessionCookie));

        await WithdrawAsync(first);
        Assert.Equal("anonymous", await here.WhoAmIAsync());
        Assert.False(here.HasCookieStartingWith(SessionCookie));
    }

    [Fact]
    public async Task ATabThatTakesItsOwnBack_LeavesTheOtherOnesTicket()
    {
        var second = await AnnounceAsync();
        var renew = await EndOthersAsync();

        await WithdrawAsync(second);

        Assert.Equal(Renewed, await LeadsToAsync(here, renew));
        Assert.Equal(me, await here.WhoAmIAsync());
    }

    // An open page in a second tab leaves for the signed-out page by itself.
    [Fact]
    public async Task ASecondTabThatLeavesByItself_DoesNotCostTheSession()
    {
        var renew = await EndOthersAsync();

        Assert.Equal("/", await LeadsToAsync(here, "/account/logout?ended=true"));

        Assert.Equal(Renewed, await LeadsToAsync(here, renew));
        Assert.Equal(me, await here.WhoAmIAsync());
    }

    // The provider would sign that tab in again without a click, as after any other refusal.
    [Fact]
    public async Task TheSignInPage_InAnotherTab_DoesNotGoToTheRememberedProviderByItself()
    {
        const string remembered = "; bw_login_method=github";
        await EndOthersAsync();

        var refused = await SendWithOldCookieAsync("/account/login", remembered);
        host.Clock.Advance(SessionRenewal.Ttl);
        using var visitor = new HttpRequestMessage(HttpMethod.Get, "/account/login");
        visitor.Headers.Add("Cookie", remembered[2..]);
        var nobody = await underWay.SendAsync(visitor);

        Assert.StartsWith("/oauth-select", refused.Headers.Location!.ToString(), StringComparison.Ordinal);
        Assert.StartsWith("/account/external?provider=github", nobody.Headers.Location!.ToString(), StringComparison.Ordinal);
    }

    // A link on somebody else's page must not sign anybody out, in this minute either.
    [Fact]
    public async Task ALinkToTheSignOut_StillAsksFirst()
    {
        var renew = await EndOthersAsync();

        var page = await (await here.GetAsync("/account/logout?ticket=made-up")).Content.ReadAsStringAsync();

        Assert.Contains("<form method=\"post\" action=\"/account/logout\"", page, StringComparison.Ordinal);
        Assert.Equal(Renewed, await LeadsToAsync(here, renew));
    }

    [Fact]
    public async Task SignOut_BeforeTheRenewal_Holds()
    {
        var renew = await EndOthersAsync();

        await SignOutAsync();
        Assert.False(here.HasCookieStartingWith(SessionCookie));

        // The renewal had left with the old cookie already.
        await SendWithOldCookieAsync(renew);
        Assert.False(underWay.HasCookieStartingWith(SessionCookie));
        Assert.Equal("anonymous", await underWay.WhoAmIAsync());
    }

    [Fact]
    public async Task SignOut_AfterTheRenewal_ButBeforeItsAnswer_Holds()
    {
        var renew = await EndOthersAsync();
        await SendWithOldCookieAsync(renew);
        Assert.True(underWay.HasCookieStartingWith(SessionCookie));

        await SignOutAsync();

        // Now the new cookie arrives.
        Assert.Equal("anonymous", await underWay.WhoAmIAsync());
        Assert.False(underWay.HasCookieStartingWith(SessionCookie));
    }

    [Fact]
    public async Task SignOut_WhileThePasswordIsBeingSaved_Holds()
    {
        await here.GetAsync(OAuthFlowTestHost.AnnouncePath);
        await SignOutAsync();
        var renew = await (await SendWithOldCookieAsync(OAuthFlowTestHost.EndOthersPath)).Content.ReadAsStringAsync();
        Assert.StartsWith(SessionRenewal.Path, renew, StringComparison.Ordinal);
        host.Clock.Advance(TimeSpan.FromMilliseconds(5));

        await SendWithOldCookieAsync(renew);

        Assert.False(underWay.HasCookieStartingWith(SessionCookie));
        Assert.Equal("anonymous", await underWay.WhoAmIAsync());
    }

    [Fact]
    public async Task SignOut_WithTheNewCookie_Holds()
    {
        Assert.Equal(Renewed, await LeadsToAsync(here, await EndOthersAsync()));

        await SignOutAsync();

        Assert.False(here.HasCookieStartingWith(SessionCookie));
        Assert.Equal("anonymous", await here.WhoAmIAsync());
    }

    private static async Task<string> LeadsToAsync(TestBrowser browser, string path) =>
        (await browser.GetAsync(path)).Headers.Location!.ToString();

    // The renewal comes a little later: a session that begins in the very millisecond the others ended counts as ended.
    private async Task<string> EndOthersAsync()
    {
        var renew = await (await here.GetAsync(OAuthFlowTestHost.EndOthersPath)).Content.ReadAsStringAsync();
        host.Clock.Advance(TimeSpan.FromMilliseconds(5));
        return renew;
    }

    private async Task<string> AnnounceAsync() =>
        await (await here.GetAsync(OAuthFlowTestHost.AnnouncePath)).Content.ReadAsStringAsync();

    private async Task WithdrawAsync(string by) =>
        (await here.GetAsync($"{OAuthFlowTestHost.WithdrawPath}?by={by}")).EnsureSuccessStatusCode();

    // The header's button.
    private async Task SignOutAsync() =>
        (await here.PostFormAsync("/account/logout", new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = await here.AntiforgeryTokenAsync(),
        })).EnsureSuccessStatusCode();

    private async Task<HttpResponseMessage> SendWithOldCookieAsync(string path, string more = "")
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.Add("Cookie", $"{SessionCookie}={old}{more}");
        return await underWay.SendAsync(request);
    }
}
