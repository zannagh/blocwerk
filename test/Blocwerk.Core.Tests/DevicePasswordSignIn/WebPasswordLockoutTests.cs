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
/// The web form shares the app's checks: with two-factor on, the right password hands off to the code without clearing
/// the count of failures, and a locked account is refused even with the right password.
/// </summary>
public sealed class WebPasswordLockoutTests
{
    private const string Password = "correct-horse-1";

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task PasswordChoiceSurvivesTheSecondFactor(bool secondFactor, bool keep)
    {
        using var h = new WallTestHarness();
        var protection = new EphemeralDataProtectionProvider();
        var totp = new TotpService(protection);
        var secret = totp.GenerateSecret();
        var user = await AddUserAsync(h, failures: 0);
        await using var db = h.CreateContext();
        user.TotpEnabled = secondFactor;
        user.TotpSecretProtected = totp.Protect(secret);
        db.Update(user);
        await db.SaveChangesAsync();

        var auth = Substitute.For<IAuthenticationService>();
        await using var services = new ServiceCollection().AddSingleton(auth).BuildServiceProvider();
        var controller = Controller(h, protection);
        controller.HttpContext.RequestServices = services;
        controller.Request.Headers.Cookie = "bw_login_method=github";
        await controller.PasswordLogin("anna", Password, keep);
        if (secondFactor)
        {
            var pending = controller.Response.Headers.SetCookie.Single(c => c!.StartsWith("bw_totp_pending=", StringComparison.Ordinal));
            controller = Controller(h, protection);
            controller.HttpContext.RequestServices = services;
            controller.Request.Headers.Cookie = pending!.Split(';')[0] + "; bw_login_method=github";
            await controller.TotpVerify(DevicePasswordSignInTestHost.CodeFor(secret));
        }

        await auth.Received().SignInAsync(
            Arg.Any<HttpContext>(), Arg.Any<string>(), Arg.Any<System.Security.Claims.ClaimsPrincipal>(),
            Arg.Is<AuthenticationProperties>(p => p.IsPersistent == keep && p.ExpiresUtc.HasValue == keep));
        Assert.Equal(!keep, controller.Response.Headers.SetCookie.Any(c => c!.StartsWith("bw_login_method=", StringComparison.Ordinal)));
        var returning = Assert.Single(controller.Response.Headers.SetCookie, c => c!.StartsWith("blocwerk-returning=", StringComparison.Ordinal));
        Assert.Equal(keep, returning!.StartsWith("blocwerk-returning=1;", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(true, "/oauth-select?perror=1")]
    [InlineData(false, "/oauth-select?perror=1&keep=0")]
    public async Task AFailedPasswordCarriesAnUntickedChoiceBack(bool keep, string expected)
    {
        using var h = new WallTestHarness();
        await AddUserAsync(h, failures: 0);

        var result = await Controller(h).PasswordLogin("anna", "not-the-password", keep);

        Assert.Equal(expected, Assert.IsType<RedirectResult>(result).Url);
    }

    [Theory]
    [InlineData(true, "/oauth-select?perror=code")]
    [InlineData(false, "/oauth-select?perror=code&keep=0")]
    public async Task AFailedSecondFactorCarriesAnUntickedChoiceBack(bool keep, string expected)
    {
        using var h = new WallTestHarness();
        var protection = new EphemeralDataProtectionProvider();
        var totp = new TotpService(protection);
        var user = await AddUserAsync(h, failures: 0);
        await using (var db = h.CreateContext())
        {
            user.TotpSecretProtected = totp.Protect(totp.GenerateSecret());
            db.Update(user);
            await db.SaveChangesAsync();
        }

        var controller = Controller(h, protection);
        await controller.PasswordLogin("anna", Password, keep);
        var last = string.Empty;
        for (var attempt = 0; attempt < 10 && !last.StartsWith("/oauth-select", StringComparison.Ordinal); attempt++)
        {
            var pending = controller.Response.Headers.SetCookie.Last(c => c!.StartsWith("bw_totp_pending=", StringComparison.Ordinal));
            controller = Controller(h, protection);
            controller.Request.Headers.Cookie = pending!.Split(';')[0];
            last = Assert.IsType<RedirectResult>(await controller.TotpVerify("000000")).Url;
        }

        Assert.Equal(expected, last);
    }

    [Fact]
    public async Task ASecondFactorOverItsTimeLimitUnticksTheBox()
    {
        using var h = new WallTestHarness();

        // No pending cookie: the browser dropped it when the challenge's time ran out.
        var result = await Controller(h).TotpVerify("123456");

        Assert.Equal("/oauth-select?perror=code&keep=0", Assert.IsType<RedirectResult>(result).Url);
    }

    [Fact]
    public async Task TwoFactorOn_TheRightPasswordKeepsTheFailureCount()
    {
        using var h = new WallTestHarness();
        var user = await AddUserAsync(h, failures: 3);

        var result = await Controller(h).PasswordLogin("anna", Password);

        Assert.Equal("/account/totp", Assert.IsType<RedirectResult>(result).Url);
        await using var db = h.CreateContext();
        Assert.Equal(3, (await db.Users.AsNoTracking().FirstAsync(u => u.Id == user.Id)).FailedAuthCount);
    }

    [Fact]
    public async Task ALockedAccount_IsTheGenericFailure_EvenWithTheRightPassword()
    {
        using var h = new WallTestHarness();
        await AddUserAsync(h, failures: 5, lockedFor: TimeSpan.FromMinutes(10));

        var result = await Controller(h).PasswordLogin("anna", Password);

        Assert.Equal("/oauth-select?perror=1&keep=0", Assert.IsType<RedirectResult>(result).Url);
    }

    private static async Task<User> AddUserAsync(WallTestHarness h, int failures, TimeSpan? lockedFor = null)
    {
        await using var db = h.CreateContext();
        var user = new User
        {
            Identifier = $"local__{Guid.NewGuid():N}",
            LoginUsername = "anna",
            PasswordHash = new PasswordService().Hash(Password),
            TotpEnabled = true,
            TotpSecretProtected = "protected",
            FailedAuthCount = failures,
            LockoutUntil = lockedFor is { } span ? DateTimeOffset.UtcNow.Add(span) : null,
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return user;
    }

    private static AccountController Controller(WallTestHarness h, EphemeralDataProtectionProvider? protection = null)
    {
        var passwords = new PasswordService();
        var url = Substitute.For<IUrlHelper>();
        url.IsLocalUrl(Arg.Any<string>()).Returns(true);
        protection ??= new EphemeralDataProtectionProvider();
        return new AccountController(
            null!, null!, null!, null!, h.DbContextFactory, null!, new PasswordLoginService(h.DbContextFactory, passwords), passwords,
            new LoginLockoutService(h.DbContextFactory), new TotpService(protection), Substitute.For<IKioskContext>(), null!, protection, null!, null!)
        {
            Url = url,
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() },
        };
    }
}
