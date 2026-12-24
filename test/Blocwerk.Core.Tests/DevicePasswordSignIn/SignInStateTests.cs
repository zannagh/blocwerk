// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Controllers;
using Blocwerk.Authentication.Services;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.SecondFactor;
using Blocwerk.Core.Services;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.DevicePasswordSignIn;

/// <summary>A password sign-in finishes on the account as its password step found it.</summary>
public sealed class SignInStateTests : IDisposable
{
    private const string Password = "correct-horse-1";
    private const string PendingCookie = "bw_totp_pending=";

    private readonly WallTestHarness h = new();
    private readonly EphemeralDataProtectionProvider protection = new();
    private readonly IKioskContext kiosk = Substitute.For<IKioskContext>();
    private readonly IAuthenticationService auth = Substitute.For<IAuthenticationService>();
    private readonly ServiceProvider services;

    public SignInStateTests() => services = new ServiceCollection().AddSingleton(auth).BuildServiceProvider();

    /// <summary>"Sign out everywhere" and a new password both store the moment; the code is right in every case.</summary>
    [Theory]
    [InlineData(false, 0, true)]
    [InlineData(false, 2, true)]
    [InlineData(true, 0, false)]
    [InlineData(true, 2, false)]
    public async Task TheCode_FinishesTheSignIn_OnlyWhileTheSessionsWereNotEndedSinceThePassword(bool endedMeanwhile, int wrongCodesFirst, bool signedIn)
    {
        var (user, secret) = await AddUserAsync(withTotp: true);
        await EndSessionsAsync(user.Id, DateTimeOffset.UtcNow.AddDays(-1));
        var controller = Controller();
        await controller.PasswordLogin("anna", Password);

        for (var i = 0; i < wrongCodesFirst; i++)
        {
            controller = Next(controller);
            await controller.TotpVerify("000");
        }

        if (endedMeanwhile)
        {
            await EndSessionsAsync(user.Id, DateTimeOffset.UtcNow);
        }

        controller = Next(controller);
        var result = await controller.TotpVerify(DevicePasswordSignInTestHost.CodeFor(secret));

        Assert.Equal(signedIn, result is LocalRedirectResult);
        await auth.Received(signedIn ? 1 : 0).SignInAsync(
            Arg.Any<HttpContext>(), Arg.Any<string>(), Arg.Any<System.Security.Claims.ClaimsPrincipal>(), Arg.Any<AuthenticationProperties>());
    }

    /// <summary>The check the web form and the app share: the hash takes its time, and the account moves on meanwhile.</summary>
    [Theory]
    [InlineData(false, false, PasswordCheckOutcome.Passed)]
    [InlineData(false, true, PasswordCheckOutcome.TotpRequired)]
    [InlineData(true, false, PasswordCheckOutcome.Failed)]
    [InlineData(true, true, PasswordCheckOutcome.Failed)]
    public async Task ThePassword_Counts_OnlyWhenTheSessionsWereNotEndedWhileItWasChecked(bool endedMeanwhile, bool withTotp, PasswordCheckOutcome expected)
    {
        var (user, _) = await AddUserAsync(withTotp);
        var slow = Substitute.For<IPasswordService>();
        slow.Verify(Arg.Any<string>(), Password).Returns(_ =>
        {
            if (endedMeanwhile)
            {
                using var db = h.CreateContext();
                db.Users.Where(u => u.Id == user.Id).ExecuteUpdate(s => s.SetProperty(u => u.SessionsEndedAt, DateTimeOffset.UtcNow));
            }

            return true;
        });

        var result = await Check(slow).CheckPasswordAsync("anna", Password);

        Assert.Equal(expected, result.Outcome);
        Assert.Equal(expected == PasswordCheckOutcome.Failed, result.User is null);
    }

    [Fact]
    public async Task AnAccountErasedWhileItsPasswordWasChecked_DoesNotPass()
    {
        var (user, _) = await AddUserAsync(withTotp: false);
        var slow = Substitute.For<IPasswordService>();
        slow.Verify(Arg.Any<string>(), Password).Returns(_ =>
        {
            using var db = h.CreateContext();
            db.Users.Where(u => u.Id == user.Id).ExecuteUpdate(s => s.SetProperty(u => u.DeletedAt, DateTimeOffset.UtcNow));
            return true;
        });

        Assert.Equal(PasswordCheckOutcome.Failed, (await Check(slow).CheckPasswordAsync("anna", Password)).Outcome);
    }

    [Fact]
    public async Task TwoFactorSwitchedOnWhileThePasswordWasChecked_AsksForTheCode()
    {
        var (user, _) = await AddUserAsync(withTotp: false);
        var slow = Substitute.For<IPasswordService>();
        slow.Verify(Arg.Any<string>(), Password).Returns(_ =>
        {
            using var db = h.CreateContext();
            db.Users.Where(u => u.Id == user.Id).ExecuteUpdate(s => s.SetProperty(u => u.TotpEnabled, true));
            return true;
        });

        Assert.Equal(PasswordCheckOutcome.TotpRequired, (await Check(slow).CheckPasswordAsync("anna", Password)).Outcome);
    }

    /// <summary>The app sends the password and the code together, so only the moment between the two checks is left.</summary>
    [Fact]
    public async Task ARightCode_IsRefusedAndNotUsedUp_WhenTheSessionsEndedAfterThePassword()
    {
        var (user, secret) = await AddUserAsync(withTotp: true);
        await EndSessionsAsync(user.Id, DateTimeOffset.UtcNow);

        var (outcome, proven) = await Check(new PasswordService()).CheckTotpAsync(user.Id, DevicePasswordSignInTestHost.CodeFor(secret), user.SessionsEndedAt);

        Assert.Equal((TotpCheckOutcome.Refused, null), (outcome, proven));
        await using var db = h.CreateContext();
        Assert.Null((await db.Users.AsNoTracking().SingleAsync(u => u.Id == user.Id)).TotpLastUsedStep);
    }

    /// <summary>The person waits for the next code and need not type the password again; no wrong try is counted.</summary>
    [Fact]
    public async Task AUsedCode_StaysOnTheSecondStep_AndSaysSo()
    {
        var (user, secret) = await AddUserAsync(withTotp: true);
        var code = DevicePasswordSignInTestHost.CodeFor(secret);
        await Check(new PasswordService()).CheckTotpAsync(user.Id, code, null);
        var controller = Controller();
        await controller.PasswordLogin("anna", Password);

        controller = Next(controller);
        var used = await controller.TotpVerify(code);
        controller = Next(controller);
        var next = await controller.TotpVerify(DevicePasswordSignInTestHost.CodeFor(secret, next: true));

        Assert.StartsWith("/account/totp?terror=used", Assert.IsType<RedirectResult>(used).Url, StringComparison.Ordinal);
        Assert.IsType<LocalRedirectResult>(next);
    }

    /// <summary>None of these ends the sign-in: the person reads what is wrong and enters the code again.</summary>
    [Fact]
    public async Task TheLastRecoveryCode_StaysOnTheSecondStep_UntilTheTickIsSet()
    {
        var (user, _) = await AddUserAsync(withTotp: true);
        var code = await AddRecoveryCodeAsync(user.Id);
        var controller = Controller();
        await controller.PasswordLogin("anna", Password);

        controller = Next(controller);
        var malformed = await controller.TotpVerify(code[..^1], recovery: true);
        controller = Next(controller);
        var malformedTicked = await controller.TotpVerify(code[..^1], recovery: true, switchOff: true);
        controller = Next(controller);
        var wrongTicked = await controller.TotpVerify(RecoveryCodeFormat.New(), recovery: true, switchOff: true);
        controller = Next(controller);
        var last = await controller.TotpVerify(code, recovery: true);
        controller = Next(controller);
        var ticked = await controller.TotpVerify(code, recovery: true, switchOff: true);

        Assert.Equal("/account/totp?terror=form&recovery=true", Assert.IsType<RedirectResult>(malformed).Url);
        Assert.Equal("/account/totp?terror=form&recovery=true&switchOff=true", Assert.IsType<RedirectResult>(malformedTicked).Url);
        Assert.Equal("/account/totp?terror=1&recovery=true&switchOff=true", Assert.IsType<RedirectResult>(wrongTicked).Url);
        Assert.Equal("/account/totp?terror=last&recovery=true", Assert.IsType<RedirectResult>(last).Url);
        Assert.IsType<LocalRedirectResult>(ticked);
    }

    [Fact]
    public async Task AWallTablet_TakesNoRecoveryCode()
    {
        var (user, _) = await AddUserAsync(withTotp: true);
        var code = await AddRecoveryCodeAsync(user.Id);
        kiosk.IsKiosk.Returns(true);
        var controller = Controller();
        await controller.PasswordLogin("anna", Password);

        controller = Next(controller);
        var refused = await controller.TotpVerify(code, recovery: true, switchOff: true);

        Assert.Equal("/account/totp?terror=tablet&recovery=true", Assert.IsType<RedirectResult>(refused).Url);
        await using var db = h.CreateContext();
        Assert.Equal(1, await db.RecoveryCodes.CountAsync());
    }

    /// <summary>A sign-in begun on the version before this one, whose cookie has no moment, starts again.</summary>
    [Fact]
    public async Task ACookieOfTheVersionBefore_LeadsBackToTheSignInPage()
    {
        var (user, secret) = await AddUserAsync(withTotp: true);
        var old = $"{user.Id:N}||{DateTimeOffset.UtcNow.AddMinutes(5).ToUnixTimeSeconds()}|0|1";
        var controller = Controller();
        controller.Request.Headers.Cookie = PendingCookie + protection.CreateProtector("Blocwerk.TotpPending.v1").Protect(old);

        var result = await controller.TotpVerify(DevicePasswordSignInTestHost.CodeFor(secret));

        Assert.Equal("/oauth-select?perror=code&keep=0", Assert.IsType<RedirectResult>(result).Url);
        await using var db = h.CreateContext();
        Assert.Equal(0, (await db.Users.AsNoTracking().SingleAsync(u => u.Id == user.Id)).FailedAuthCount);
    }

    [Fact]
    public void ThePendingSignIn_ReadsBackAsWritten_UntilItsTimeIsOver()
    {
        var now = DateTimeOffset.FromUnixTimeMilliseconds(1_798_000_000_123);
        var pending = new TotpPending(Guid.NewGuid(), now.AddDays(-1), "/walls?a=1|2", IsPersistent: true, Attempts: 3);
        var never = new TotpPending(Guid.NewGuid(), null, null, IsPersistent: false);

        Assert.Equal(pending, TotpPending.Read(pending.Write(now.AddMinutes(5)), now));
        Assert.Equal(never, TotpPending.Read(never.Write(now.AddMinutes(5)), now));
        Assert.Null(TotpPending.Read(pending.Write(now.AddMinutes(5)), now.AddMinutes(6)));

        // As a version before this one wrote it: the password is asked for again.
        Assert.Null(TotpPending.Read($"{Guid.NewGuid():N}||{now.AddMinutes(5).ToUnixTimeSeconds()}|0|1", now));
    }

    public void Dispose()
    {
        services.Dispose();
        h.Dispose();
    }

    private async Task EndSessionsAsync(Guid userId, DateTimeOffset at)
    {
        await using var db = h.CreateContext();
        await db.Users.Where(u => u.Id == userId).ExecuteUpdateAsync(s => s.SetProperty(u => u.SessionsEndedAt, at));
    }

    private async Task<(User User, string Secret)> AddUserAsync(bool withTotp)
    {
        var totp = new TotpService(protection);
        var secret = totp.GenerateSecret();
        await using var db = h.CreateContext();
        var user = new User
        {
            Identifier = $"local__{Guid.NewGuid():N}",
            LoginUsername = "anna",
            PasswordHash = new PasswordService().Hash(Password),
            TotpEnabled = withTotp,
            TotpSecretProtected = totp.Protect(secret),
        };
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return (user, secret);
    }

    // One code, so it is the last one.
    private async Task<string> AddRecoveryCodeAsync(Guid userId)
    {
        await using var db = h.CreateContext();
        var code = RecoveryCodeFormat.New();
        db.RecoveryCodes.Add(new RecoveryCode { UserId = userId, CodeHash = RecoveryCodeFormat.Hash(userId, RecoveryCodeFormat.Read(code)!) });
        await db.SaveChangesAsync();
        return code;
    }

    private PasswordCredentialCheck Check(IPasswordService passwords) => new(
        new PasswordLoginService(h.DbContextFactory, passwords), passwords, new LoginLockoutService(h.DbContextFactory), new TotpService(protection), h.DbContextFactory,
        new SecondFactorMail(Substitute.For<IEmailSender>(), NullLogger<SecondFactorMail>.Instance));

    // The next request of the same browser: the pending cookie of the last answer goes back.
    private AccountController Next(AccountController last)
    {
        var next = Controller();
        var pending = last.Response.Headers.SetCookie.LastOrDefault(c => c!.StartsWith(PendingCookie, StringComparison.Ordinal));
        next.Request.Headers.Cookie = pending?.Split(';')[0] ?? string.Empty;
        return next;
    }

    private AccountController Controller()
    {
        var passwords = new PasswordService();
        var url = Substitute.For<IUrlHelper>();
        url.IsLocalUrl(Arg.Any<string>()).Returns(true);
        return new AccountController(
            null!, null!, null!, null!, h.DbContextFactory, null!, new PasswordLoginService(h.DbContextFactory, passwords), passwords,
            new LoginLockoutService(h.DbContextFactory), new TotpService(protection), kiosk, null!, protection, null!,
            new SecondFactorMail(Substitute.For<IEmailSender>(), NullLogger<SecondFactorMail>.Instance))
        {
            Url = url,
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { RequestServices = services } },
        };
    }
}
