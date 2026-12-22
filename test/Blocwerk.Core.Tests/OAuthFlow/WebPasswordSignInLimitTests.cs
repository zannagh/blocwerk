// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Endpoints;
using Blocwerk.Authentication.Services;
using Microsoft.AspNetCore.DataProtection;
using NSubstitute;

namespace Blocwerk.Core.Tests.OAuthFlow;

/// <summary>
/// The web's password form takes a limited number of attempts from one address. Beyond it the sign-in page says to wait,
/// and the password check, which counts failures against the account, is not asked at all.
/// </summary>
public sealed class WebPasswordSignInLimitTests : IAsyncLifetime
{
    private const string Hall = "10.0.0.9";

    private OAuthFlowTestHost host = null!;
    private TestBrowser browser = null!;
    private string token = null!;

    public async Task InitializeAsync()
    {
        host = await OAuthFlowTestHost.StartAsync();
        browser = host.NewBrowser();
        token = await browser.AntiforgeryTokenAsync();
    }

    public async Task DisposeAsync()
    {
        browser.Dispose();
        await host.DisposeAsync();
    }

    [Fact]
    public async Task BeyondTheLimit_ThePageSaysToWait_AndNoAccountIsAsked()
    {
        for (var i = 0; i < WebPasswordSignInRateLimit.AttemptsPerWindow; i++)
        {
            Assert.Equal("/oauth-select?perror=1", await SignInAsync("anna", Hall));
        }

        host.PasswordLogins.ClearReceivedCalls();

        Assert.Equal("/oauth-select?perror=limit", await SignInAsync("anna", Hall));
        await host.PasswordLogins.DidNotReceive().FindByLoginUsernameAsync(Arg.Any<string>());
        Assert.Equal("/oauth-select?perror=1", await SignInAsync("anna", "10.0.0.10"));
    }

    /// <summary>The code's form has only the code; where to go and the choice wait in the cookie.</summary>
    [Theory]
    [InlineData("/walls", true, "/oauth-select?perror=limit&returnUrl=%2Fwalls")]
    [InlineData("/walls", false, "/oauth-select?perror=limit&keep=0&returnUrl=%2Fwalls")]
    [InlineData("https://evil.example/", true, "/oauth-select?perror=limit")]
    public async Task TheAuthenticatorsCode_IsCountedWithThePasswords_AndKeepsWhereToGo(string returnUrl, bool keep, string expected)
    {
        for (var i = 0; i < WebPasswordSignInRateLimit.AttemptsPerWindow; i++)
        {
            Assert.DoesNotContain("perror=limit", await PostCodeAsync());
        }

        var pending = new TotpPending(Guid.NewGuid(), null, returnUrl, keep).Write(DateTimeOffset.UtcNow.AddMinutes(5));
        browser.SetCookie("bw_totp_pending", host.Protection.CreateProtector("Blocwerk.TotpPending.v1").Protect(pending));

        Assert.Equal(expected, await PostCodeAsync());
        Assert.Equal("/oauth-select?perror=limit", await SignInAsync("anna", Hall));

        Task<string?> PostCodeAsync() => PostAsync("/account/totp/verify", Hall, new() { ["code"] = "000000" });
    }

    [Fact]
    public async Task AnIpv6Caller_IsOneAddress_WhateverItTakesOfItsSlash64()
    {
        for (var i = 1; i <= WebPasswordSignInRateLimit.AttemptsPerWindow; i++)
        {
            Assert.Equal("/oauth-select?perror=1", await SignInAsync("anna", $"2001:db8:1:2::{i:x}"));
        }

        Assert.Equal("/oauth-select?perror=limit", await SignInAsync("anna", "2001:db8:1:2:aaaa:bbbb:cccc:dddd"));
        Assert.Equal("/oauth-select?perror=1", await SignInAsync("anna", "2001:db8:1:3::1"));
    }

    [Theory]
    [InlineData("/walls/1?tab=a&b=c", true, "/oauth-select?perror=limit&returnUrl=%2Fwalls%2F1%3Ftab%3Da%26b%3Dc")]
    [InlineData("/walls", false, "/oauth-select?perror=limit&keep=0&returnUrl=%2Fwalls")]
    [InlineData("https://evil.example/", true, "/oauth-select?perror=limit")]
    [InlineData("//evil.example/", true, "/oauth-select?perror=limit")]
    public async Task ARefusedAttempt_KeepsWhereToGo_AndTheChoice(string returnUrl, bool keep, string expected)
    {
        for (var i = 0; i < WebPasswordSignInRateLimit.AttemptsPerWindow; i++)
        {
            await SignInAsync("anna", Hall);
        }

        Assert.Equal(expected, await SignInAsync("anna", Hall, returnUrl, keep));
    }

    /// <summary>Posts the form as somebody at <paramref name="address"/> and returns where it leads.</summary>
    private async Task<string?> SignInAsync(string name, string address, string? returnUrl = null, bool keep = true)
    {
        var fields = new Dictionary<string, string>
        {
            ["username"] = name,
            ["password"] = "not-the-password",
        };
        if (keep)
        {
            fields["keepSignedIn"] = "true";
        }

        if (returnUrl is not null)
        {
            fields["returnUrl"] = returnUrl;
        }

        return await PostAsync("/account/password", address, fields);
    }

    private async Task<string?> PostAsync(string path, string address, Dictionary<string, string> fields)
    {
        fields["__RequestVerificationToken"] = token;
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = new FormUrlEncodedContent(fields) };
        request.Headers.Add("X-Forwarded-For", address);
        using var response = await browser.SendAsync(request);
        return response.Headers.Location?.ToString();
    }
}
