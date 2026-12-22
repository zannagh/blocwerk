// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Endpoints;
using Blocwerk.Core.Configuration;
using System.Net;
using Blocwerk.Web;
using Blocwerk.Web.Endpoints;
using Blocwerk.Web.State;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;

namespace Blocwerk.Core.Tests;

/// <summary>
/// With the proxy listed, a forged <c>X-Forwarded-For</c> from a sender that is not listed changes no address the per-address
/// limits count. Each case runs the real forwarded-headers middleware with the options <see cref="TrustedProxies"/> builds.
/// </summary>
public sealed class TrustedProxiesForwardingTests
{
    private static readonly IPAddress Stranger = IPAddress.Parse("203.0.113.9");
    private static readonly IPAddress Proxy = IPAddress.Parse("10.0.0.2");

    [Fact]
    public async Task ForgedHeader_FromAnUnlistedSender_ChangesNoCountedAddress()
    {
        var http = await ForwardAsync(["10.0.0.0/8"], Stranger, "198.51.100.7");

        Assert.Equal(Stranger, http.Connection.RemoteIpAddress);
        Assert.Equal("203.0.113.9", FeedAddress.PartitionOf(http.Connection.RemoteIpAddress));
        Assert.Equal("reg:203.0.113.9", KioskThrottleRegistry.RegistrationScopes(http.Connection.RemoteIpAddress?.ToString())[0].Key);
    }

    [Fact]
    public async Task RotatingTheForgedHeader_DoesNotGiveTheSenderAFreshReadBucket()
    {
        using var limiter = new AnonymousReadRateLimiter(burst: 1, perPeriod: 1, period: TimeSpan.FromHours(1));

        var first = await ForwardAsync(["10.0.0.0/8"], Stranger, "198.51.100.1");
        var second = await ForwardAsync(["10.0.0.0/8"], Stranger, "198.51.100.2");

        Assert.True(limiter.TryAcquire(first.Connection.RemoteIpAddress));
        Assert.False(limiter.TryAcquire(second.Connection.RemoteIpAddress));
    }

    [Fact]
    public async Task AListedProxy_ReportsTheClient_AndIgnoresWhatTheClientPrependedItself()
    {
        var http = await ForwardAsync(["10.0.0.0/8"], Proxy, "198.51.100.99, 198.51.100.7");

        Assert.Equal(IPAddress.Parse("198.51.100.7"), http.Connection.RemoteIpAddress);
    }

    [Fact]
    public async Task ASecondListedProxy_IsWalkedPast_ToTheClient()
    {
        var http = await ForwardAsync(["10.0.0.0/8"], Proxy, "198.51.100.7, 10.0.0.9");

        Assert.Equal(IPAddress.Parse("198.51.100.7"), http.Connection.RemoteIpAddress);
    }

    [Fact]
    public async Task AnEmptyList_KeepsTheHistoricalBehaviour_AnySendersHeaderIsBelieved()
    {
        var http = await ForwardAsync([], Stranger, "198.51.100.7");

        Assert.Equal(IPAddress.Parse("198.51.100.7"), http.Connection.RemoteIpAddress);
        Assert.Equal(1, new ForwardedHeadersOptions().ForwardLimit);
        var options = new ForwardedHeadersOptions();
        TrustedProxies.Apply(options, []);
        Assert.Equal(1, options.ForwardLimit);
    }

    [Fact]
    public void TheStartupCheck_RefusesAnOpenListOnlyWhenPublicFacingAndNotOptedOut()
    {
        Assert.Throws<InvalidOperationException>(() => PublicWallsSettings.Checked(enabled: true, allowUntrustedProxy: false, []));
        PublicWallsSettings.Checked(enabled: true, allowUntrustedProxy: true, []);
        PublicWallsSettings.Checked(enabled: false, allowUntrustedProxy: false, []);
        PublicWallsSettings.Checked(enabled: true, allowUntrustedProxy: false, ["10.0.0.0/8"]);
        Assert.True(TrustedProxies.IsOpen([]));
        Assert.False(TrustedProxies.IsOpen(["10.0.0.2"]));
    }

    private static async Task<DefaultHttpContext> ForwardAsync(string[] entries, IPAddress sender, string forwardedFor)
    {
        var options = new ForwardedHeadersOptions();
        TrustedProxies.Apply(options, entries);
        var http = new DefaultHttpContext();
        http.Connection.RemoteIpAddress = sender;
        http.Request.Headers["X-Forwarded-For"] = forwardedFor;
        await new ForwardedHeadersMiddleware(_ => Task.CompletedTask, NullLoggerFactory.Instance, Options.Create(options)).Invoke(http);
        return http;
    }
}
