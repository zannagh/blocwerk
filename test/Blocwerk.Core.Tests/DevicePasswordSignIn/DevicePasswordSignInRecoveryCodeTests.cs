// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Blocwerk.Core.Entities;
using Blocwerk.Core.SecondFactor;
using Blocwerk.Web.Controllers;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.DevicePasswordSignIn;

/// <summary><c>POST /api/device-link/password</c> with a recovery code in <c>totpCode</c>.</summary>
public sealed class DevicePasswordSignInRecoveryCodeTests
{
    [Fact]
    public async Task ARecoveryCode_SignsInOnce()
    {
        await using var host = await DevicePasswordSignInTestHost.StartAsync();
        var (user, _) = await host.AddUserAsync("anna", withTotp: true);
        var codes = await AddCodesAsync(host, user.Id);

        var response = await host.SignInAsync("anna", totpCode: codes[0]);
        var again = await host.SignInAsync("anna", totpCode: codes[0]);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        await DevicePasswordSignInEndpointTests.AssertErrorAsync(again, "invalid_totp");
        Assert.Equal(9, await CountAsync(host));
    }

    /// <summary>The route can't switch two-factor off, so the last code is for the browser. It stays, and is no wrong try.</summary>
    [Fact]
    public async Task TheLastRecoveryCode_SendsThePersonToTheBrowser()
    {
        await using var host = await DevicePasswordSignInTestHost.StartAsync();
        var (user, _) = await host.AddUserAsync("anna", withTotp: true);
        var codes = await AddCodesAsync(host, user.Id);
        await using (var db = host.Harness.CreateContext())
        {
            foreach (var used in codes.Skip(1))
            {
                await SecondFactorRows.UseCodeAsync(db, user.Id, RecoveryCodeFormat.Read(used)!);
            }
        }

        var response = await host.SignInAsync("anna", totpCode: codes[0]);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("last_recovery_code", body.GetProperty("error").GetString());
        Assert.Equal(DevicePasswordSignInController.LastRecoveryCodeMessage, body.GetProperty("message").GetString());
        Assert.Equal((1, 0), (await CountAsync(host), (await host.ReloadAsync(user.Id)).FailedAuthCount));
    }

    [Fact]
    public async Task AnOverlongCode_IsRefusedBeforeThePassword()
    {
        await using var host = await DevicePasswordSignInTestHost.StartAsync();
        var (user, _) = await host.AddUserAsync("anna", withTotp: true);

        var response = await host.SignInAsync("anna", "wrong-password", new string('2', DevicePasswordSignInController.MaxCodeLength + 1));

        await DevicePasswordSignInEndpointTests.AssertErrorAsync(response, "invalid_request");
        Assert.Equal(0, (await host.ReloadAsync(user.Id)).FailedAuthCount);
    }

    private static async Task<IReadOnlyList<string>> AddCodesAsync(DevicePasswordSignInTestHost host, Guid userId)
    {
        await using var db = host.Harness.CreateContext();
        return await SecondFactorRows.ReplaceCodesAsync(db, userId);
    }

    private static async Task<int> CountAsync(DevicePasswordSignInTestHost host)
    {
        await using var db = host.Harness.CreateContext();
        return await db.RecoveryCodes.CountAsync();
    }
}
