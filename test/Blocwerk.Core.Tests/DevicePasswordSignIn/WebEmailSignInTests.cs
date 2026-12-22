// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Controllers;
using Blocwerk.Authentication.Services;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Blocwerk.Core.Tests.DevicePasswordSignIn;

/// <summary>
/// The web form takes the confirmed e-mail address beside the username. An account that came with a provider has no
/// username, so after a password reset the address is the only name it can sign in with.
/// </summary>
public sealed class WebEmailSignInTests
{
    private const string Password = "correct-horse-1";
    private const string Email = "anna@example.com";
    private const string Refused = "/oauth-select?perror=1&keep=0";

    [Theory]
    [InlineData(Email)]
    [InlineData("  Anna@Example.COM ")]
    public async Task AnAccountWithoutAUsername_SignsInWithItsAddress_AfterAReset(string typed)
    {
        using var h = new WallTestHarness();
        var user = await AddAsync(h, username: null, Email, password: null);
        Assert.Equal(Refused, await SignInAsync(h, typed, Password));

        await new PasswordLoginService(h.DbContextFactory, new PasswordService()).ResetPasswordAsync(user.Id, Password);

        Assert.Equal("/walls", await SignInAsync(h, typed, Password));
        Assert.Equal(Refused, await SignInAsync(h, typed, "not-the-password"));
    }

    [Fact]
    public async Task AnAddressThatIsNotConfirmed_IsNoName()
    {
        using var h = new WallTestHarness();
        await AddAsync(h, "anna", Email, Password, verified: false);

        Assert.Equal(Refused, await SignInAsync(h, Email, Password));
        Assert.Equal("/walls", await SignInAsync(h, "anna", Password));
    }

    [Fact]
    public async Task WhereAUsernameIsSomebodyElsesAddress_TheUsernameWins()
    {
        using var h = new WallTestHarness();
        await AddAsync(h, username: null, Email, "password-of-the-address");
        var named = await AddAsync(h, Email, "other@example.com", "password-of-the-name");

        Assert.Equal("/walls", await SignInAsync(h, Email, "password-of-the-name"));
        Assert.Equal(Refused, await SignInAsync(h, Email, "password-of-the-address"));
        Assert.Equal(1, (await ReadAsync(h, named.Id)).FailedAuthCount);
    }

    [Theory]
    [InlineData("nobody")]
    [InlineData("nobody@example.com")]
    [InlineData("anna")]
    [InlineData(Email)]
    [InlineData("without-a-password@example.com")]
    [InlineData("locked")]
    [InlineData("locked@example.com")]
    public async Task EveryRefusal_ReadsTheSame_AndCostsTheSame(string typed)
    {
        using var h = new WallTestHarness();
        await AddAsync(h, "anna", Email, Password);
        await AddAsync(h, username: null, "without-a-password@example.com", password: null);
        var locked = await AddAsync(h, "locked", "locked@example.com", Password);
        var real = new LoginLockoutService(h.DbContextFactory);
        for (var i = 0; i < 5; i++)
        {
            await real.TryCountAsync(locked.Id);
        }

        var passwords = new CountingPasswordService();
        var lockout = Substitute.For<ILoginLockoutService>();
        lockout.TryCountAsync(Arg.Any<Guid>()).Returns(call => real.TryCountAsync(call.Arg<Guid>()));

        Assert.Equal(Refused, await SignInAsync(h, typed, "not-the-password", passwords, lockout));

        // A locked account waits as long as a hash takes, without one.
        Assert.Equal(typed.StartsWith("locked", StringComparison.Ordinal) ? 0 : 1, passwords.Verifies);
        await lockout.Received(1).TryCountAsync(Arg.Any<Guid>());
    }

    [Fact]
    public async Task TheLockoutCountsForTheAccount_WhicheverNameWasTyped()
    {
        using var h = new WallTestHarness();
        var user = await AddAsync(h, "anna", Email, Password);
        foreach (var typed in new[] { "anna", Email, "ANNA", Email.ToUpperInvariant() })
        {
            await SignInAsync(h, typed, "not-the-password");
        }

        Assert.Equal(4, (await ReadAsync(h, user.Id)).FailedAuthCount);
        await SignInAsync(h, Email, "not-the-password");

        Assert.Equal(Refused, await SignInAsync(h, "anna", Password));
        Assert.Equal(Refused, await SignInAsync(h, Email, Password));
    }

    private static async Task<User> AddAsync(WallTestHarness h, string? username, string email, string? password, bool verified = true)
    {
        await using var db = h.CreateContext();
        var user = new User
        {
            Identifier = $"test__{Guid.NewGuid():N}",
            LoginUsername = username,
            Email = email,
            EmailVerified = verified,
            PasswordHash = password is null ? null : new PasswordService().Hash(password),
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    private static async Task<User> ReadAsync(WallTestHarness h, Guid id)
    {
        await using var db = h.CreateContext();
        return await db.Users.AsNoTracking().SingleAsync(u => u.Id == id);
    }

    /// <summary>Posts the form and returns where it leads.</summary>
    private static async Task<string> SignInAsync(
        WallTestHarness h, string name, string password, IPasswordService? hasher = null, ILoginLockoutService? lockout = null)
    {
        var passwords = hasher ?? new PasswordService();
        var url = Substitute.For<IUrlHelper>();
        url.IsLocalUrl(Arg.Any<string>()).Returns(true);
        var protection = new EphemeralDataProtectionProvider();
        await using var services = new ServiceCollection().AddSingleton(Substitute.For<IAuthenticationService>()).BuildServiceProvider();
        var controller = new AccountController(
            null!, null!, null!, null!, h.DbContextFactory, null!, new PasswordLoginService(h.DbContextFactory, passwords), passwords,
            lockout ?? new LoginLockoutService(h.DbContextFactory), new TotpService(protection), null!, null!, protection, null!)
        {
            Url = url,
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { RequestServices = services } },
        };
        return await controller.PasswordLogin(name, password) switch
        {
            RedirectResult redirect => redirect.Url,
            LocalRedirectResult local => local.Url,
            var other => other.ToString()!,
        };
    }
}
