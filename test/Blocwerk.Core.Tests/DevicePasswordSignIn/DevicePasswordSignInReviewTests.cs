// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Blocwerk.Web.Controllers;
using Blocwerk.Web.DeviceLinks;

namespace Blocwerk.Core.Tests.DevicePasswordSignIn;

/// <summary>
/// A kiosk tablet is refused before the credentials are looked at, an account's username and e-mail share one budget,
/// and the off switch answers 404 before the body is read.
/// </summary>
public sealed class DevicePasswordSignInReviewTests
{
    [Fact]
    public async Task AKioskTablet_IsRefusedBeforeTheCredentials_AndTouchesNoLockoutOrCode()
    {
        await using var host = await DevicePasswordSignInTestHost.StartAsync(kiosk: true);
        var (user, secret) = await host.AddUserAsync("anna", withTotp: true);
        await host.SetFailuresAsync(user.Id, 2);

        var response = await host.SignInAsync("anna", totpCode: DevicePasswordSignInTestHost.CodeFor(secret!));

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(DevicePasswordSignInController.KioskRefusal, body.GetProperty("message").GetString());
        var after = await host.ReloadAsync(user.Id);
        Assert.Equal(2, after.FailedAuthCount);
        Assert.Null(after.TotpLastUsedStep);
        Assert.Equal(0, host.Passwords.Verifies);
    }

    [Fact]
    public async Task TheUsernameAndTheEmail_ShareTheAccountsBudget()
    {
        await using var host = await DevicePasswordSignInTestHost.StartAsync();
        await host.AddUserAsync("anna");
        for (var i = 0; i < DevicePasswordSignInLimits.DefaultAttemptsPerLogin / 2; i++)
        {
            await host.SignInAsync("anna", "wrong-password", address: $"10.0.9.{i}");
            await host.SignInAsync("anna@example.test", "wrong-password", address: $"10.0.10.{i}");
        }

        var byEmail = await host.SignInAsync("ANNA@example.test", address: "10.0.11.1");
        var byName = await host.SignInAsync("anna", address: "10.0.11.2");

        Assert.Equal(HttpStatusCode.TooManyRequests, byEmail.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, byName.StatusCode);
    }

    [Theory]
    [InlineData("{ not json")]
    [InlineData("")]
    [InlineData("{\"login\":\"anna\"}")]
    public async Task TurnedOff_AnyBodyIsA404(string json)
    {
        await using var host = await DevicePasswordSignInTestHost.StartAsync(enabled: false);

        var response = await host.SendRawAsync(json);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal("no-store", response.Headers.CacheControl!.ToString());
    }
}
