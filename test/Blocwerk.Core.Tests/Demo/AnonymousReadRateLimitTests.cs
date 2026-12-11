// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using Blocwerk.Web.Endpoints;
using Microsoft.AspNetCore.Http;

namespace Blocwerk.Core.Tests.Demo;

/// <summary>
/// The share-token readers' bucket on the document and asset routes, through the real document index route: an address
/// that spends it gets a bare 429 with <c>Retry-After</c>; another address and a signed-in caller do not notice.
/// </summary>
public sealed class AnonymousReadRateLimitTests
{
    [Fact]
    public async Task AnAddressOverItsBucket_Gets429_AnotherAddressAndASignedInCallerDoNot()
    {
        using var f = new DataDocumentFixture
        {
            AnonymousLimiter = new AnonymousReadRateLimiter(burst: 3, perPeriod: 1, period: TimeSpan.FromHours(1)),
        };
        await f.SeedAsync();
        var signedIn = f.Caller;
        f.Caller = null;
        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(StatusCodes.Status200OK, (await f.IndexHttpAsync(DataDocumentFixture.ShareToken, configure: From("203.0.113.7"))).Response.StatusCode);
        }

        var refused = await f.IndexHttpAsync(DataDocumentFixture.ShareToken, configure: From("203.0.113.7"));
        Assert.Equal(StatusCodes.Status429TooManyRequests, refused.Response.StatusCode);
        Assert.Equal("1", refused.Response.Headers.RetryAfter.ToString());

        // One IPv6 subscriber is one /64: another address in it shares the bucket, another /64 does not.
        for (var i = 0; i < 3; i++)
        {
            await f.IndexHttpAsync(DataDocumentFixture.ShareToken, configure: From("2001:db8:1:2::1"));
        }

        Assert.Equal(StatusCodes.Status429TooManyRequests, (await f.IndexHttpAsync(DataDocumentFixture.ShareToken, configure: From("2001:db8:1:2::99"))).Response.StatusCode);
        Assert.Equal(StatusCodes.Status200OK, (await f.IndexHttpAsync(DataDocumentFixture.ShareToken, configure: From("2001:db8:1:3::1"))).Response.StatusCode);

        f.Caller = signedIn;
        for (var i = 0; i < 5; i++)
        {
            Assert.Equal(StatusCodes.Status200OK, (await f.IndexHttpAsync(configure: From("203.0.113.7"))).Response.StatusCode);
        }
    }

    private static Action<HttpContext> From(string address) =>
        http => http.Connection.RemoteIpAddress = IPAddress.Parse(address);
}
