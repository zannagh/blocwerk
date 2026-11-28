// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.OAuth;
using Blocwerk.Authentication.Providers;
using Blocwerk.Authentication.Resources;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;

namespace Blocwerk.Core.Tests.OAuthFlow;

/// <summary>A round trip's state is single-use and short-lived, on the server and in the browser.</summary>
public sealed class OAuthStateExpiryTests
{
    private static readonly RedirectSettings ToGitHub = new() { Uri = "https://blocwerk.test/account/callback", Provider = "github" };

    [Fact]
    public void AServerSideState_IsSpentOnce()
    {
        var states = new RedirectUriProvider();
        states.AddRedirectUri("s1", ToGitHub);

        Assert.True(states.GetRedirectUri("s1", out var settings));
        Assert.Equal("github", settings.Provider);
        Assert.False(states.GetRedirectUri("s1", out _));
    }

    [Fact]
    public void AServerSideState_ExpiresAfterItsTtl_WithoutTakingAFresherOneAlong()
    {
        var clock = new ManualClock(DateTimeOffset.UtcNow);
        var states = new RedirectUriProvider(clock);
        states.AddRedirectUri("old", ToGitHub);
        clock.Advance(RedirectUriProvider.Ttl - TimeSpan.FromMinutes(1));
        states.AddRedirectUri("fresh", ToGitHub);
        clock.Advance(TimeSpan.FromMinutes(2));

        Assert.False(states.GetRedirectUri("old", out _));
        Assert.True(states.GetRedirectUri("fresh", out _));
    }

    [Fact]
    public void TheCookie_GivesTheRoundTripForItsOwnStateOnly_AndOnce()
    {
        var cookie = new OAuthRoundTripCookie(new EphemeralDataProtectionProvider());
        var start = Https();
        cookie.Write(start.Response, "s1", "google");

        Assert.Null(cookie.Peek(Returning(start).Request, "s2"));
        Assert.Equal("google", cookie.Peek(Returning(start).Request, "s1")?.Provider);

        var callback = Returning(start);
        Assert.Equal("google", cookie.Take(callback.Request, callback.Response, "s1")?.Provider);
        Assert.Contains("expires=Thu, 01 Jan 1970", callback.Response.Headers.SetCookie.ToString());
    }

    [Fact]
    public void OverHttps_TheCookieIsHostOnlySecureAndHttpOnly_AndNamedAfterItsState()
    {
        var start = Https();
        new OAuthRoundTripCookie(new EphemeralDataProtectionProvider()).Write(start.Response, "s1", "github");

        var header = start.Response.Headers.SetCookie.ToString();
        Assert.StartsWith(OAuthRoundTripCookie.NameFor("s1", secure: true) + "=", header);
        Assert.StartsWith(OAuthRoundTripCookie.SecurePrefix, header);
        Assert.NotEqual(OAuthRoundTripCookie.NameFor("s1", true), OAuthRoundTripCookie.NameFor("s2", true));
        Assert.Contains("secure", header);
        Assert.Contains("httponly", header);
        Assert.Contains("path=/", header);
        Assert.DoesNotContain("domain=", header);
    }

    [Fact]
    public void TheCookieIsLax()
    {
        var start = Https();
        new OAuthRoundTripCookie(new EphemeralDataProtectionProvider()).Write(start.Response, "s1", "github");

        Assert.Contains("samesite=lax", start.Response.Headers.SetCookie.ToString());
    }

    [Fact]
    public void ABrowserHoldsAtMostFiveRoundTrips_TheOldestGoesFirst()
    {
        var clock = new ManualClock(DateTimeOffset.UtcNow);
        var cookie = new OAuthRoundTripCookie(new EphemeralDataProtectionProvider(), clock);
        var jar = new Dictionary<string, string>();
        for (var i = 0; i < OAuthRoundTripCookie.MaxPerBrowser + 2; i++)
        {
            var next = Https();
            next.Request.Headers.Cookie = string.Join("; ", jar.Select(c => $"{c.Key}={c.Value}"));
            cookie.Write(next.Response, $"s{i}", "github");
            Apply(next.Response, jar);
            clock.Advance(TimeSpan.FromSeconds(1));
        }

        Assert.Equal(OAuthRoundTripCookie.MaxPerBrowser, jar.Count);
        Assert.DoesNotContain(OAuthRoundTripCookie.NameFor("s0", true), jar.Keys);
        Assert.DoesNotContain(OAuthRoundTripCookie.NameFor("s1", true), jar.Keys);
        Assert.Contains(OAuthRoundTripCookie.NameFor("s6", true), jar.Keys);
    }

    [Fact]
    public void OverPlainHttp_TheCookieDropsThePrefixAndSecure_SoLocalDevelopmentStillWorks()
    {
        var cookie = new OAuthRoundTripCookie(new EphemeralDataProtectionProvider());
        var start = new DefaultHttpContext();
        cookie.Write(start.Response, "s1", "github");

        var header = start.Response.Headers.SetCookie.ToString();
        Assert.StartsWith(OAuthRoundTripCookie.PlainPrefix, header);
        Assert.DoesNotContain("secure", header);
        Assert.Equal("github", cookie.Peek(Returning(start).Request, "s1")?.Provider);
    }

    [Fact]
    public void TheCookie_Expires_AndATamperedOneCountsForNothing()
    {
        var clock = new ManualClock(DateTimeOffset.UtcNow);
        var cookie = new OAuthRoundTripCookie(new EphemeralDataProtectionProvider(), clock);
        var start = Https();
        cookie.Write(start.Response, "s1", "github");

        var tampered = Https();
        tampered.Request.Headers.Cookie = $"{OAuthRoundTripCookie.NameFor("s1", true)}=not-sealed";
        Assert.Null(cookie.Peek(tampered.Request, "s1"));

        clock.Advance(OAuthRoundTripCookie.Ttl + TimeSpan.FromSeconds(1));
        Assert.Null(cookie.Peek(Returning(start).Request, "s1"));
    }

    // What a browser does with the response's Set-Cookie lines.
    private static void Apply(HttpResponse response, Dictionary<string, string> jar)
    {
        foreach (var line in response.Headers.SetCookie)
        {
            var pair = line!.Split(';')[0].Split('=', 2);
            if (line.Contains("expires=Thu, 01 Jan 1970", StringComparison.Ordinal))
            {
                jar.Remove(pair[0]);
            }
            else
            {
                jar[pair[0]] = pair[1];
            }
        }
    }

    private static DefaultHttpContext Https()
    {
        var http = new DefaultHttpContext();
        http.Request.Scheme = "https";
        return http;
    }

    private static DefaultHttpContext Returning(DefaultHttpContext start)
    {
        var next = new DefaultHttpContext();
        next.Request.Scheme = start.Request.Scheme;
        next.Request.Headers.Cookie = start.Response.Headers.SetCookie.ToString().Split(';')[0];
        return next;
    }
}
