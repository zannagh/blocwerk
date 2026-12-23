// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using System.Net.Http.Json;
using Blocwerk.Authentication.Services;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Blocwerk.Web.Controllers;
using Blocwerk.Web.Endpoints;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using OtpNet;

namespace Blocwerk.Core.Tests.DevicePasswordSignIn;

/// <summary>
/// An in-memory host for <c>POST /api/device-link/password</c>: the real controller, limits and setting, the
/// real credential check (password login, lockout, TOTP) and key service over an isolated database.
/// </summary>
internal sealed class DevicePasswordSignInTestHost : IAsyncDisposable
{
    public const string Route = "/api/device-link/password";
    public const string Password = "correct-horse-1";
    private const string AddressHeader = "X-Test-Remote-Address";

    private readonly WebApplication app;

    private DevicePasswordSignInTestHost(WebApplication app, WallTestHarness harness, CountingPasswordService passwords, TotpService totp)
    {
        this.app = app;
        Harness = harness;
        Passwords = passwords;
        Totp = totp;
        Client = app.GetTestClient();
    }

    public WallTestHarness Harness { get; }

    public CountingPasswordService Passwords { get; }

    public TotpService Totp { get; }

    public HttpClient Client { get; }

    public static async Task<DevicePasswordSignInTestHost> StartAsync(bool enabled = true, bool kiosk = false)
    {
        var harness = new WallTestHarness();
        var passwords = new CountingPasswordService();
        var totp = new TotpService(new EphemeralDataProtectionProvider());
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { EnvironmentName = "Production" });
        builder.WebHost.UseTestServer();
        builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?> { ["DeviceSignIn:PasswordEnabled"] = enabled.ToString() });
        builder.Services.AddDevicePasswordSignIn(builder.Configuration);
        builder.Services.AddControllers().AddApplicationPart(typeof(DevicePasswordSignInController).Assembly);
        builder.Services.AddSingleton<IDbContextFactory<BlocwerkDbContext>>(harness.DbContextFactory);
        builder.Services.AddSingleton<IPasswordService>(passwords);
        builder.Services.AddSingleton<ITotpService>(totp);
        builder.Services.AddScoped(_ =>
        {
            var context = Substitute.For<IKioskContext>();
            context.IsKiosk.Returns(kiosk);
            return context;
        });
        builder.Services.AddScoped<IPasswordLoginService, PasswordLoginService>();
        builder.Services.AddScoped<ILoginLockoutService, LoginLockoutService>();
        builder.Services.AddScoped<PasswordCredentialCheck>();
        builder.Services.AddSingleton(Substitute.For<IEmailSender>());
        builder.Services.AddSingleton<SecondFactorMail>();
        builder.Services.AddScoped<IApiKeyService, ApiKeyService>();

        var app = builder.Build();
        app.Use((http, next) =>
        {
            if (http.Request.Headers.TryGetValue(AddressHeader, out var address))
            {
                http.Connection.RemoteIpAddress = IPAddress.Parse(address.ToString());
            }

            return next(http);
        });
        app.UseRateLimiter();
        app.MapControllers();
        await app.StartAsync();
        return new DevicePasswordSignInTestHost(app, harness, passwords, totp);
    }

    /// <summary>An account with a login name, a password and a confirmed e-mail, optionally with two-factor on.</summary>
    public async Task<(User User, string? Secret)> AddUserAsync(string login, bool withTotp = false, bool withPassword = true)
    {
        await using var db = Harness.CreateContext();
        var secret = withTotp ? Totp.GenerateSecret() : null;
        var user = new User
        {
            Identifier = $"local__{Guid.NewGuid():N}",
            DisplayName = login,
            LoginUsername = login,
            PasswordHash = withPassword ? Passwords.Hash(Password) : null,
            Email = $"{login.ToLowerInvariant()}@example.test",
            EmailVerified = true,
            TotpEnabled = withTotp,
            TotpSecretProtected = secret is null ? null : Totp.Protect(secret),
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return (user, secret);
    }

    public async Task<User> ReloadAsync(Guid userId)
    {
        await using var db = Harness.CreateContext();
        return await db.Users.AsNoTracking().FirstAsync(u => u.Id == userId);
    }

    public async Task<ApiKey> KeyAsync(Guid keyId)
    {
        await using var db = Harness.CreateContext();
        return await db.ApiKeys.IgnoreQueryFilters().AsNoTracking().FirstAsync(k => k.Id == keyId);
    }

    /// <summary>The code an authenticator shows now for <paramref name="secret"/>, or the one after it, which is taken already.</summary>
    public static string CodeFor(string secret, bool next = false) =>
        new Totp(Base32Encoding.ToBytes(secret)).ComputeTotp(DateTime.UtcNow.AddSeconds(next ? 30 : 0));

    public Task<HttpResponseMessage> SignInAsync(
        string login,
        string password = Password,
        string? totpCode = null,
        string address = "10.0.0.1",
        string device = "Test iPhone")
    {
        var request = new HttpRequestMessage(HttpMethod.Post, Route)
        {
            Content = JsonContent.Create(new { login, password, totpCode, device }),
        };
        request.Headers.Add(AddressHeader, address);
        return Client.SendAsync(request);
    }

    /// <summary>Posts <paramref name="json"/> as it is, malformed or not.</summary>
    public Task<HttpResponseMessage> SendRawAsync(string json, string address = "10.0.0.1")
    {
        var request = new HttpRequestMessage(HttpMethod.Post, Route)
        {
            Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json"),
        };
        request.Headers.Add(AddressHeader, address);
        return Client.SendAsync(request);
    }

    /// <summary>Sets the account's failure count, as earlier wrong tries would have.</summary>
    public async Task SetFailuresAsync(Guid userId, int failures)
    {
        await using var db = Harness.CreateContext();
        var user = await db.Users.FirstAsync(u => u.Id == userId);
        user.FailedAuthCount = failures;
        await db.SaveChangesAsync();
    }

    public async ValueTask DisposeAsync()
    {
        Client.Dispose();
        await app.StopAsync();
        await app.DisposeAsync();
        Harness.Dispose();
    }
}
