// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Assets.Partition;
using Blocwerk.Web;
using Microsoft.AspNetCore.Http;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>The remembered page leaves the browser with the next page that is not its account's.</summary>
public sealed class LastPageCookieMiddlewareTests
{
    private const string Alice = "u-abcdefghijklmnopqrst";
    private const string Bob = "u-bbbbbbbbbbbbbbbbbbbb";

    [Theory]
    [InlineData(Alice + ":/walls", "anon")] // signed out, or the session ran out
    [InlineData(Alice + ":/walls", "none")] // a visitor link
    [InlineData(Alice + ":/walls", "k-abcdefghijklmnopqrst")] // a tablet
    [InlineData(Alice + ":/walls", Bob)] // another account
    [InlineData("/walls", "anon")] // a value of before
    [InlineData("/walls", Alice)]
    [InlineData(Alice + ":/visit/tok", Alice)] // no page to come back to
    public async Task APageThatIsNotItsAccounts_ClearsIt(string stored, string partition)
    {
        Assert.Contains("blocwerk-last-page=; expires=Thu, 01 Jan 1970", await SetCookieAsync(stored, Resolves(partition)));
    }

    [Fact]
    public async Task ItsAccountsPage_KeepsIt()
    {
        Assert.Empty(await SetCookieAsync(Alice + ":/walls", Resolves(Alice)));
    }

    /// <summary>A server that cannot tell who is there decides nothing; the start page does not follow the value either.</summary>
    [Fact]
    public async Task AnUnknownReader_KeepsIt()
    {
        var failing = Substitute.For<ICachePartitionResolver>();
        failing.ResolveAsync().Returns<string>(_ => throw new InvalidOperationException("boom"));

        Assert.Empty(await SetCookieAsync(Alice + ":/walls", failing));
    }

    [Theory]
    [InlineData("GET", "image/avif,*/*", Alice + ":/walls")]
    [InlineData("POST", "text/html", Alice + ":/walls")]
    [InlineData("GET", "text/html", null)]
    public async Task OnlyAPageLoadThatCarriesIt_AsksWhoIsThere(string method, string accept, string? stored)
    {
        var partitions = Resolves("anon");

        Assert.Empty(await SetCookieAsync(stored, partitions, method, accept));
        await partitions.DidNotReceive().ResolveAsync();
    }

    private static ICachePartitionResolver Resolves(string partition)
    {
        var partitions = Substitute.For<ICachePartitionResolver>();
        partitions.ResolveAsync().Returns(partition);
        return partitions;
    }

    // The Set-Cookie of one request; the rest of the pipeline always runs.
    private static async Task<string> SetCookieAsync(
        string? stored, ICachePartitionResolver partitions, string method = "GET", string accept = "text/html,application/xhtml+xml")
    {
        var context = new DefaultHttpContext();
        context.Request.Method = method;
        context.Request.Headers.Accept = accept;
        if (stored is not null)
        {
            context.Request.Headers.Cookie = $"{LastPageRedirect.CookieName}={Uri.EscapeDataString(stored)}";
        }

        var ran = false;
        await new LastPageCookieMiddleware(_ =>
        {
            ran = true;
            return Task.CompletedTask;
        }).InvokeAsync(context, partitions);

        Assert.True(ran);
        return context.Response.Headers.SetCookie.ToString();
    }
}
