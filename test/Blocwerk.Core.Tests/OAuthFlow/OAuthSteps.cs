// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.OAuthFlow;

/// <summary>The hops of a browser OAuth round trip, one request each, as the browser makes them.</summary>
internal static class OAuthSteps
{
    /// <summary>Clicks a provider on the sign-in page; returns the state the provider is sent.</summary>
    public static async Task<string> BeginLoginAsync(this TestBrowser browser, string provider)
    {
        var response = await browser.GetAsync($"/account/external?provider={provider}");
        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        return StateOf(response) ?? throw new InvalidOperationException("The login did not go out to the provider.");
    }

    /// <summary>Submits the profile page's "Link" form; returns the state, or null when it went nowhere.</summary>
    public static async Task<string?> BeginLinkAsync(this TestBrowser browser, string provider)
    {
        var token = await browser.AntiforgeryTokenAsync();
        var response = await browser.PostFormAsync("/account/link", new Dictionary<string, string>
        {
            ["provider"] = provider,
            ["__RequestVerificationToken"] = token,
        });
        return StateOf(response);
    }

    /// <summary>The provider sending the browser back; returns the <c>/signing-in</c> URL it is forwarded to.</summary>
    public static async Task<string> ReturnFromProviderAsync(this TestBrowser browser, string state, string code)
    {
        var response = await browser.GetAsync($"/oauth-callback?state={Uri.EscapeDataString(state)}&code={Uri.EscapeDataString(code)}");
        var location = response.Headers.Location?.ToString() ?? string.Empty;
        Assert.StartsWith("/signing-in?", location);
        return location;
    }

    /// <summary>What the <c>/signing-in</c> page forwards to, carrying the state and code of its URL.</summary>
    public static Task<HttpResponseMessage> CompleteAsync(this TestBrowser browser, string state, string code) =>
        browser.GetAsync($"/account/callback?state={Uri.EscapeDataString(state)}&code={Uri.EscapeDataString(code)}");

    /// <summary>A whole sign-in by <paramref name="subject"/> at <paramref name="provider"/>; returns who the browser is.</summary>
    public static async Task<string> SignInAsync(this TestBrowser browser, OAuthFlowTestHost host, string provider, string subject)
    {
        var state = await browser.BeginLoginAsync(provider);
        var code = host.Providers.Issue(provider, subject);
        await browser.ReturnFromProviderAsync(state, code);
        var done = await browser.CompleteAsync(state, code);
        Assert.Equal("/walls", done.Headers.Location?.ToString());
        return await browser.WhoAmIAsync();
    }

    /// <summary>The id of the account the browser is signed in as, or "anonymous".</summary>
    public static async Task<string> WhoAmIAsync(this TestBrowser browser)
    {
        var response = await browser.GetAsync(OAuthFlowTestHost.WhoAmIPath);
        return await response.Content.ReadAsStringAsync();
    }

    /// <summary>The ticketed sign-out path the server would navigate this browser's session to.</summary>
    public static async Task<string> LogoutPathAsync(this TestBrowser browser)
    {
        var response = await browser.GetAsync(OAuthFlowTestHost.LogoutTicketPath);
        return await response.Content.ReadAsStringAsync();
    }

    /// <summary>The account that owns <paramref name="provider"/>/<paramref name="subject"/>, or null.</summary>
    public static async Task<string?> OwnerOfAsync(this OAuthFlowTestHost host, string provider, string subject)
    {
        await using var db = host.Db.CreateDbContext();
        var identity = await db.UserIdentities.AsNoTracking()
            .FirstOrDefaultAsync(i => i.Provider == provider && i.ProviderUserId == subject);
        return identity?.UserId.ToString();
    }

    private static string? StateOf(HttpResponseMessage response)
    {
        var location = response.Headers.Location;
        if (location is null || !location.IsAbsoluteUri)
        {
            return null;
        }

        var query = QueryHelpers.ParseQuery(location.Query);
        return query.TryGetValue("state", out var state) ? state.ToString() : null;
    }
}
