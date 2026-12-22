// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using System.Security.Claims;
using Blocwerk.Authentication.Endpoints;
using Blocwerk.Web.Endpoints;
using Blocwerk.Web.State;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace Blocwerk.Core.Tests;

/// <summary>The limits per address count an IPv6 caller by its /64 and an IPv4 caller by its address.</summary>
public sealed class AddressLimitTests
{
    [Theory]
    [InlineData(ApiKeyLoginEndpoints.RateLimitPolicy, ApiKeyLoginEndpoints.PermitsPerWindow)]
    [InlineData(AppleSignInRateLimit.NoncePolicy, AppleSignInRateLimit.NoncesPerWindow)]
    [InlineData(AppleSignInRateLimit.SignInPolicy, AppleSignInRateLimit.SignInsPerWindow)]
    [InlineData(DeviceLinkRateLimit.Policy, DeviceLinkRateLimit.PermitsPerWindow)]
    [InlineData(RunnerApiEndpoints.RateLimitPolicy, RunnerApiEndpoints.AddressBurst)]
    [InlineData(RunnerApiEndpoints.ScanFilesRateLimitPolicy, RunnerApiEndpoints.ScanFilesBurst)]
    public async Task APolicy_CountsAnIpv6CallerByItsNetwork(string policy, int permits)
    {
        await using var app = await StartAsync(policy);
        var server = app.GetTestServer();

        for (var i = 1; i <= permits; i++)
        {
            Assert.Equal(StatusCodes.Status204NoContent, await CallAsync(server, $"2001:db8:1:2::{i:x}"));
        }

        Assert.Equal(StatusCodes.Status429TooManyRequests, await CallAsync(server, "2001:db8:1:2:aaaa:bbbb:cccc:dddd"));
        Assert.Equal(StatusCodes.Status204NoContent, await CallAsync(server, "2001:db8:1:3::1"));
        Assert.Equal(StatusCodes.Status204NoContent, await CallAsync(server, "192.0.2.1"));
    }

    [Fact]
    public void RegisteringATablet_IsCountedByTheNetworkToo()
    {
        Assert.Equal("reg:2001:db8:1:2::/64", KioskThrottleRegistry.RegistrationScopes(IPAddress.Parse("2001:db8:1:2::1"))[0].Key);
        Assert.Equal("reg:192.0.2.1", KioskThrottleRegistry.RegistrationScopes(IPAddress.Parse("192.0.2.1"))[0].Key);
        Assert.Equal("reg:unknown", KioskThrottleRegistry.RegistrationScopes(null)[0].Key);
    }

    [Fact]
    public void AScanUpload_IsCountedByThePerson_AndWithoutOneByTheNetwork()
    {
        var http = new DefaultHttpContext();
        http.Connection.RemoteIpAddress = IPAddress.Parse("2001:db8:1:2::1");

        Assert.Equal("address:2001:db8:1:2::/64", WallScanBeginGate.CallerKey(http));
        Assert.Equal("address:2001:db8:1:2::/64", WallScanRateLimiter.PartitionKey(http));

        http.User = new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, "anna")], "test"));
        Assert.Equal("user:anna", WallScanBeginGate.CallerKey(http));
    }

    private static async Task<int> CallAsync(TestServer server, string address)
    {
        var answered = await server.SendAsync(http =>
        {
            http.Request.Path = "/limited";
            http.Connection.RemoteIpAddress = IPAddress.Parse(address);
        });
        return answered.Response.StatusCode;
    }

    private static async Task<WebApplication> StartAsync(string policy)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            EnvironmentName = "Production",
            ContentRootPath = AppContext.BaseDirectory,
        });
        builder.WebHost.UseTestServer();
        builder.Services.AddApiKeyLogin();
        builder.Services.AddAppleSignInWeb();
        builder.Services.AddDeviceLinkRateLimit();

        // The bucket refills in proportion to the time passed: 4000 an hour is more than one call a second, which a slow
        // machine gets back during the burst. 4000 a year is one in two hours.
        RunnerApiEndpoints.AddRunnerRateLimit(builder.Services, TimeSpan.FromDays(365));

        var app = builder.Build();
        app.UseRateLimiter();
        app.MapGet("/limited", () => Results.NoContent()).RequireRateLimiting(policy);
        await app.StartAsync();
        return app;
    }
}
