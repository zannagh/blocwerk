// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using Blocwerk.Web.DeviceLinks;
using Blocwerk.Web.Endpoints;

namespace Blocwerk.Core.Tests.DevicePasswordSignIn;

/// <summary>The app's password sign-in with two-factor on, and its limits per address and per login name.</summary>
public sealed class DevicePasswordSignInTotpAndLimitTests
{
    [Fact]
    public async Task TwoFactorOn_TheRightPasswordAsksForTheCode_AndClearsNothing()
    {
        await using var host = await DevicePasswordSignInTestHost.StartAsync();
        var (user, _) = await host.AddUserAsync("anna", withTotp: true);
        await host.SignInAsync("anna", "wrong-password");

        var response = await host.SignInAsync("anna");

        await DevicePasswordSignInEndpointTests.AssertErrorAsync(response, "totp_required");
        Assert.Equal(1, (await host.ReloadAsync(user.Id)).FailedAuthCount);
    }

    [Fact]
    public async Task TwoFactorOn_AWrongPasswordWithACode_IsTheGenericRefusal()
    {
        await using var host = await DevicePasswordSignInTestHost.StartAsync();
        var (_, secret) = await host.AddUserAsync("anna", withTotp: true);

        var response = await host.SignInAsync("anna", "wrong-password", DevicePasswordSignInTestHost.CodeFor(secret!));

        await DevicePasswordSignInEndpointTests.AssertErrorAsync(response, "invalid_grant");
    }

    [Fact]
    public async Task AWrongCode_IsInvalidTotpAndCounts()
    {
        await using var host = await DevicePasswordSignInTestHost.StartAsync();
        var (user, secret) = await host.AddUserAsync("anna", withTotp: true);
        var wrong = DevicePasswordSignInTestHost.CodeFor(secret!) == "000000" ? "111111" : "000000";

        var response = await host.SignInAsync("anna", totpCode: wrong);

        await DevicePasswordSignInEndpointTests.AssertErrorAsync(response, "invalid_totp");
        Assert.Equal(1, (await host.ReloadAsync(user.Id)).FailedAuthCount);
    }

    [Fact]
    public async Task TheRightCode_SignsIn_ClearsTheCount_AndCannotBeReplayed()
    {
        await using var host = await DevicePasswordSignInTestHost.StartAsync();
        var (user, secret) = await host.AddUserAsync("anna", withTotp: true);
        await host.SignInAsync("anna", "wrong-password");
        var code = DevicePasswordSignInTestHost.CodeFor(secret!);

        var response = await host.SignInAsync("anna", totpCode: code);
        var replay = await host.SignInAsync("anna", totpCode: code);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await DevicePasswordSignInEndpointTests.AssertErrorAsync(replay, "invalid_totp");
        Assert.Equal(0, (await host.ReloadAsync(user.Id)).FailedAuthCount);
    }

    [Fact]
    public async Task WrongCodes_LockTheAccount_SoTheRightPasswordAndCodeAreRefused()
    {
        await using var host = await DevicePasswordSignInTestHost.StartAsync();
        var (_, secret) = await host.AddUserAsync("anna", withTotp: true);
        var wrong = DevicePasswordSignInTestHost.CodeFor(secret!) == "000000" ? "111111" : "000000";
        for (var i = 0; i < 5; i++)
        {
            await host.SignInAsync("anna", totpCode: wrong, address: $"10.0.4.{i}");
        }

        var response = await host.SignInAsync("anna", totpCode: DevicePasswordSignInTestHost.CodeFor(secret!), address: "10.0.5.1");

        await DevicePasswordSignInEndpointTests.AssertErrorAsync(response, "invalid_grant");
    }

    [Fact]
    public async Task Attempts_AreLimitedPerAddress()
    {
        await using var host = await DevicePasswordSignInTestHost.StartAsync();
        for (var i = 0; i < DevicePasswordSignInRateLimit.AttemptsPerWindow; i++)
        {
            await host.SignInAsync($"user{i}", "wrong-password", address: "10.0.0.9");
        }

        var limited = await host.SignInAsync("someone", "wrong-password", address: "10.0.0.9");
        var elsewhere = await host.SignInAsync("someone", "wrong-password", address: "10.0.0.10");

        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.NotNull(limited.Headers.RetryAfter);
        Assert.Equal(HttpStatusCode.BadRequest, elsewhere.StatusCode);
    }

    [Fact]
    public async Task Attempts_FromOneIpv6Slash64_ShareTheLimit()
    {
        await using var host = await DevicePasswordSignInTestHost.StartAsync();
        for (var i = 1; i <= DevicePasswordSignInRateLimit.AttemptsPerWindow; i++)
        {
            await host.SignInAsync($"user{i}", "wrong-password", address: $"2001:db8:1:2::{i:x}");
        }

        var limited = await host.SignInAsync("someone", "wrong-password", address: "2001:db8:1:2:aaaa:bbbb:cccc:dddd");
        var elsewhere = await host.SignInAsync("someone", "wrong-password", address: "2001:db8:1:3::1");

        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, elsewhere.StatusCode);
    }

    [Fact]
    public async Task Attempts_AreLimitedPerLogin_FromAnyAddress_WhetherItExistsOrNot()
    {
        await using var host = await DevicePasswordSignInTestHost.StartAsync();
        await host.AddUserAsync("anna");
        for (var i = 0; i < DevicePasswordSignInLimits.DefaultAttemptsPerLogin; i++)
        {
            await host.SignInAsync(i % 2 == 0 ? "anna" : " ANNA ", "wrong-password", address: $"10.0.6.{i}");
            await host.SignInAsync("ghost", "wrong-password", address: $"10.0.7.{i}");
        }

        var anna = await host.SignInAsync("anna", address: "10.0.8.1");
        var ghost = await host.SignInAsync("ghost", address: "10.0.8.2");
        var other = await host.SignInAsync("other", address: "10.0.8.3");

        Assert.Equal(HttpStatusCode.TooManyRequests, anna.StatusCode);
        Assert.NotNull(anna.Headers.RetryAfter);
        Assert.Equal(HttpStatusCode.TooManyRequests, ghost.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, other.StatusCode);
    }
}
