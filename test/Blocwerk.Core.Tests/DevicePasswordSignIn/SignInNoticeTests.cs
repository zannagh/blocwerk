// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Controllers;
using Blocwerk.Authentication.Services;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Enums;
using Blocwerk.Core.SecondFactor;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.AccountChanges;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.DevicePasswordSignIn;

/// <summary>Where a finished sign-in goes when the owner should hear something about their two-factor.</summary>
public sealed class SignInNoticeTests : IDisposable
{
    private const string PendingCookie = "bw_totp_pending=";
    private const string Notice = "/account/sign-in-notice?returnUrl=%2Fwalls%2Fmine";

    private readonly WallTestHarness h = new();
    private readonly EphemeralDataProtectionProvider protection = new();
    private readonly IKioskContext kiosk = Substitute.For<IKioskContext>();
    private readonly ServiceProvider services =
        new ServiceCollection().AddSingleton(Substitute.For<IAuthenticationService>()).BuildServiceProvider();

    /// <summary>Signs in with the authenticator's code; the codes and the event are what is told.</summary>
    [Theory]
    [InlineData(10, null, false, "/walls/mine")]
    [InlineData(3, null, false, Notice)]
    [InlineData(0, null, false, Notice)]
    [InlineData(10, 1, false, Notice)]
    [InlineData(10, 31, false, "/walls/mine")]
    [InlineData(0, 1, true, "/walls/mine")]
    public async Task ASignIn_StopsAtTheNotice_OnlyWhenThereIsOne(int codesLeft, int? eventDaysAgo, bool tablet, string expected)
    {
        var account = await TwoFactorAccount.AddAsync(h);
        await account.AddCodesAsync(codesLeft);
        kiosk.IsKiosk.Returns(tablet);
        if (eventDaysAgo is { } days)
        {
            await using var db = h.CreateContext();
            await SecondFactorRows.NoteAsync(db, account.User.Id, SecondFactorEvent.RecoveryCodeUsed, DateTimeOffset.UtcNow.AddDays(-days));
        }

        var controller = Controller(account);
        await controller.PasswordLogin("anna", TwoFactorAccount.Password, returnUrl: "/walls/mine");
        var done = await Next(controller, account).TotpVerify(account.Code());

        Assert.Equal(expected, Assert.IsType<LocalRedirectResult>(done).Url);
    }

    [Fact]
    public async Task ACodeWithTheTick_LeadsToTheNotice_WhichNamesBoth()
    {
        var account = await TwoFactorAccount.AddAsync(h);
        var codes = await account.AddCodesAsync();
        var controller = Controller(account);
        await controller.PasswordLogin("anna", TwoFactorAccount.Password, returnUrl: "/walls/mine");

        var done = await Next(controller, account).TotpVerify(codes[0], recovery: true, switchOff: true);

        Assert.Equal(Notice, Assert.IsType<LocalRedirectResult>(done).Url);
        await using var db = h.CreateContext();
        var status = await SecondFactorStatus.ReadAsync(db, account.User.Id);
        Assert.Equal((false, 0, SecondFactorEvent.SwitchedOffAtSignIn), (status!.On, status.CodesLeft, status.Event));
        Assert.True(status.PhoneMayBeLost);
    }

    /// <summary>The right code on the last try: back to the password, but the person has to know why.</summary>
    [Fact]
    public async Task TheLastCodeOnTheLastTry_SaysWhatToDo()
    {
        var account = await TwoFactorAccount.AddAsync(h);
        var last = (await account.AddCodesAsync(keep: 1))[0];
        var controller = Controller(account);
        await controller.PasswordLogin("anna", TwoFactorAccount.Password, returnUrl: "/walls/mine");
        IActionResult answer = new EmptyResult();
        for (var i = 0; i < 5; i++)
        {
            controller = Next(controller, account);
            answer = await controller.TotpVerify(last, recovery: true);
        }

        Assert.StartsWith("/oauth-select?perror=last", Assert.IsType<RedirectResult>(answer).Url, StringComparison.Ordinal);
        Assert.Equal(1, await account.CodesLeftAsync());
    }

    public void Dispose()
    {
        services.Dispose();
        h.Dispose();
    }

    // The next request of the same browser: the pending cookie of the last answer goes back.
    private AccountController Next(AccountController last, TwoFactorAccount account)
    {
        var next = Controller(account);
        var pending = last.Response.Headers.SetCookie.LastOrDefault(c => c!.StartsWith(PendingCookie, StringComparison.Ordinal));
        next.Request.Headers.Cookie = pending?.Split(';')[0] ?? string.Empty;
        return next;
    }

    private AccountController Controller(TwoFactorAccount account)
    {
        var passwords = new PasswordService();
        var url = Substitute.For<IUrlHelper>();
        url.IsLocalUrl(Arg.Any<string>()).Returns(true);
        return new AccountController(
            null!, null!, null!, null!, h.DbContextFactory, null!, new PasswordLoginService(h.DbContextFactory, passwords), passwords,
            new LoginLockoutService(h.DbContextFactory), account.Totp, kiosk, null!, protection, null!,
            new SecondFactorMail(Substitute.For<IEmailSender>(), NullLogger<SecondFactorMail>.Instance))
        {
            Url = url,
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext { RequestServices = services } },
        };
    }
}
