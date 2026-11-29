// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;

namespace Blocwerk.Core.Tests.DevicePasswordSignIn;

/// <summary>
/// The app's password sign-in over HTTP: the device link's envelope and key on success, one generic refusal for every
/// wrong login, the shared lockout, and the instance switch.
/// </summary>
public sealed class DevicePasswordSignInEndpointTests
{
    [Fact]
    public async Task TheRightPassword_GetsAFreshDeviceKeyLikeTheDeviceLink()
    {
        await using var host = await DevicePasswordSignInTestHost.StartAsync();
        var (user, _) = await host.AddUserAsync("Blocwerk-Tester");

        var response = await host.SignInAsync("blocwerk-tester");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl!.ToString());
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.StartsWith(ApiKey.TokenPrefix, body.GetProperty("token").GetString());
        Assert.Equal("iPhone: Test iPhone", body.GetProperty("name").GetString());
        var key = await host.KeyAsync(body.GetProperty("keyId").GetGuid());
        Assert.Equal(user.Id, key.UserId);
        Assert.True(key.IsDevice);
        Assert.Null(key.RevokedAt);
        Assert.True(DateTimeOffset.UtcNow - key.CreatedAt < AppleSignInFreshness);
    }

    [Fact]
    public async Task TheConfirmedEmail_SignsInToo()
    {
        await using var host = await DevicePasswordSignInTestHost.StartAsync();
        await host.AddUserAsync("anna");

        var response = await host.SignInAsync("Anna@Example.test");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task AWrongPassword_IsTheGenericRefusalAndCounts()
    {
        await using var host = await DevicePasswordSignInTestHost.StartAsync();
        var (user, _) = await host.AddUserAsync("anna");

        var response = await host.SignInAsync("anna", "wrong-password");

        await AssertErrorAsync(response, "invalid_grant");
        Assert.Equal(1, (await host.ReloadAsync(user.Id)).FailedAuthCount);
    }

    [Theory]
    [InlineData("nobody")]
    [InlineData("nobody@example.test")]
    [InlineData("nopassword")]
    public async Task AnUnknownLoginOrAnAccountWithoutPassword_AnswersAsAWrongPasswordAndSpendsOneHash(string login)
    {
        await using var host = await DevicePasswordSignInTestHost.StartAsync();
        await host.AddUserAsync("anna");
        await host.AddUserAsync("nopassword", withPassword: false);
        var wrong = await host.SignInAsync("anna", "wrong-password");
        var afterWrong = host.Passwords.Verifies;

        var unknown = await host.SignInAsync(login, "wrong-password");

        Assert.Equal(wrong.StatusCode, unknown.StatusCode);
        Assert.Equal(await wrong.Content.ReadAsStringAsync(), await unknown.Content.ReadAsStringAsync());
        Assert.Equal(1, afterWrong);
        Assert.Equal(2, host.Passwords.Verifies);
    }

    [Fact]
    public async Task FiveWrongPasswords_LockTheAccount_EvenForTheRightOne()
    {
        await using var host = await DevicePasswordSignInTestHost.StartAsync();
        var (user, _) = await host.AddUserAsync("anna");
        for (var i = 0; i < 5; i++)
        {
            await host.SignInAsync("anna", "wrong-password", address: $"10.0.2.{i}");
        }

        var verifiesBefore = host.Passwords.Verifies;
        var response = await host.SignInAsync("anna", address: "10.0.3.1");

        await AssertErrorAsync(response, "invalid_grant");
        Assert.NotNull((await host.ReloadAsync(user.Id)).LockoutUntil);
        Assert.Equal(verifiesBefore + 1, host.Passwords.Verifies);
    }

    [Fact]
    public async Task TurnedOff_TheRouteIsA404()
    {
        await using var host = await DevicePasswordSignInTestHost.StartAsync(enabled: false);
        await host.AddUserAsync("anna");

        var response = await host.SignInAsync("anna");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(0, host.Passwords.Verifies);
    }

    [Theory]
    [InlineData("", "pw", "Test iPhone")]
    [InlineData("anna", "", "Test iPhone")]
    [InlineData("anna", "pw", "")]
    public async Task AMissingField_IsAnInvalidRequest(string login, string password, string device)
    {
        await using var host = await DevicePasswordSignInTestHost.StartAsync();

        var response = await host.SignInAsync(login, password, device: device);

        await AssertErrorAsync(response, "invalid_request");
    }

    internal static async Task AssertErrorAsync(HttpResponseMessage response, string error)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl!.ToString());
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(error, body.GetProperty("error").GetString());
    }

    private static TimeSpan AppleSignInFreshness => Blocwerk.Core.AppleSignIn.AppleSignInService.LinkKeyMaxAge;
}
