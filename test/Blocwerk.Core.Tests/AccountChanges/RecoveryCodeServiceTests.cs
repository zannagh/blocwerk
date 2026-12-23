// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Services;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Enums;
using Blocwerk.Core.SecondFactor;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests.AccountChanges;

/// <summary>Ten new recovery codes for the signed-in person.</summary>
public sealed class RecoveryCodeServiceTests : IDisposable
{
    private readonly WallTestHarness h = new();

    [Fact]
    public async Task NewCodes_EndTheOldOnes_AndAreStoredNowhere()
    {
        var account = await TwoFactorAccount.AddAsync(h);
        var old = await account.AddCodesAsync(keep: 3);

        var codes = await account.RecoveryCodes.MakeAsync(TwoFactorAccount.Password, account.Code());

        Assert.NotNull(codes);
        Assert.Equal((10, 10, 10), (codes.Count, codes.Distinct().Count(), await account.RecoveryCodes.CountAsync()));
        Assert.Equal(SecondFactorEvent.NewCodes, (await account.ReloadAsync()).SecondFactorEvent);
        var (subject, text) = Assert.Single(account.Mails());
        Assert.Equal("New recovery codes were made", subject);
        await using (var db = h.CreateContext())
        {
            var stored = string.Join(' ', await db.RecoveryCodes.Select(c => c.CodeHash).ToListAsync()).ToUpperInvariant();
            Assert.All(codes, code =>
            {
                Assert.DoesNotContain(RecoveryCodeFormat.Read(code)!, stored);
                Assert.DoesNotContain(code, text);
            });
        }

        Assert.Equal(TotpCheckOutcome.WrongCode, await account.SignInAsync(old[0]));
        Assert.Equal(TotpCheckOutcome.Passed, await account.SignInAsync(codes[0]));
    }

    /// <summary>A page open since before the address changed still knows the old one.</summary>
    [Fact]
    public async Task TheMailAboutNewCodes_GoesToTheAddressOfNow()
    {
        var account = await TwoFactorAccount.AddAsync(h);
        await account.ChangeAsync(u => u.Email = "new@example.test");

        Assert.NotNull(await account.RecoveryCodes.MakeAsync(TwoFactorAccount.Password, account.Code()));

        var mail = Assert.Single(account.Mail.ReceivedCalls(), c => c.GetMethodInfo().Name == nameof(IEmailSender.SendAsync));
        Assert.Equal("new@example.test", mail.GetArguments()[0]);
    }

    /// <summary>One code out of a fake sign-in page must not become ten that last.</summary>
    [Fact]
    public async Task TheCodeOfTheSignIn_MakesNone()
    {
        var account = await TwoFactorAccount.AddAsync(h);
        var old = await account.AddCodesAsync();
        var code = account.Code();
        await account.SignInAsync(code);

        await Assert.ThrowsAsync<UsedAuthenticatorCodeException>(() => account.RecoveryCodes.MakeAsync(TwoFactorAccount.Password, code));

        Assert.Equal(TotpCheckOutcome.Passed, await account.SignInAsync(old[0]));
        Assert.NotNull(await account.RecoveryCodes.MakeAsync(TwoFactorAccount.Password, account.Code(next: true)));
    }

    [Theory]
    [InlineData("wrong", true)]
    [InlineData(TwoFactorAccount.Password, false)]
    public async Task AWrongPasswordOrCode_ChangesNothing(string password, bool rightCode)
    {
        var account = await TwoFactorAccount.AddAsync(h);
        var old = await account.AddCodesAsync();

        Assert.Null(await account.RecoveryCodes.MakeAsync(password, rightCode ? account.Code() : "12"));

        Assert.Equal(TotpCheckOutcome.Passed, await account.SignInAsync(old[0]));
        Assert.Null((await account.ReloadAsync()).TotpLastUsedStep);
    }

    /// <summary>Without two-factor, or with a row whose secret is gone, the password alone must not make any.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WithoutAnAuthenticator_NoneAreMade(bool on)
    {
        var account = await TwoFactorAccount.AddAsync(h);
        await account.ChangeAsync(u => (u.TotpEnabled, u.TotpSecretProtected) = (on, null));

        await Assert.ThrowsAsync<UserFacingException>(() => account.RecoveryCodes.MakeAsync(TwoFactorAccount.Password, null));

        Assert.Equal(0, await account.CodesLeftAsync());
    }

    [Fact]
    public async Task AWallTabletAndAnAppKey_MakeNone()
    {
        var kiosk = Substitute.For<IKioskContext>();
        kiosk.IsKiosk.Returns(true);
        var key = Substitute.For<IApiKeySessionContext>();
        key.IsApiKeySession.Returns(true);
        var reauth = Substitute.For<IAccountReauthService>();

        await Assert.ThrowsAsync<KioskRestrictedException>(() => new RecoveryCodeService(h.CurrentUser, reauth, h.DbContextFactory, null!, kiosk).MakeAsync("a", "b"));
        await Assert.ThrowsAsync<ApiKeySessionRestrictedException>(
            () => new RecoveryCodeService(h.CurrentUser, reauth, h.DbContextFactory, null!, apiKeySession: key).MakeAsync("a", "b"));

        Assert.Empty(reauth.ReceivedCalls());
    }

    /// <summary>The codes belong to the second factor; a new password is the first.</summary>
    [Fact]
    public async Task ANewPassword_LeavesTheCodes()
    {
        var account = await TwoFactorAccount.AddAsync(h);
        await account.AddCodesAsync();

        await account.OwnPassword.SetAsync("anna", "another-horse-2", TwoFactorAccount.Password, account.Code());

        Assert.Equal(10, await account.CodesLeftAsync());
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public async Task WithoutAConfirmedAddressOrAMailServer_TheAccountRemembers(bool verified, bool configured)
    {
        var account = await TwoFactorAccount.AddAsync(h);
        account.Mail.IsConfigured.Returns(configured);
        await account.ChangeAsync(u => u.EmailVerified = verified);
        var codes = await account.AddCodesAsync();

        Assert.Equal(TotpCheckOutcome.Passed, await account.SignInAsync(codes[0]));

        Assert.Empty(account.Mails());
        Assert.Equal(SecondFactorEvent.RecoveryCodeUsed, (await account.ReloadAsync()).SecondFactorEvent);
    }

    [Fact]
    public async Task AMailServerThatRefuses_KeepsNobodyOut()
    {
        var account = await TwoFactorAccount.AddAsync(h);
        account.Mail.SendAsync(default!, default!, default!, default, default).ReturnsForAnyArgs(Task.FromException(new TimeoutException()));
        var codes = await account.AddCodesAsync();

        Assert.Equal(TotpCheckOutcome.Passed, await account.SignInAsync(codes[0]));
    }

    /// <summary>The code is used up by then; whoever waits here tries again and loses another.</summary>
    [Fact]
    public async Task AMailServerThatNeverAnswers_HoldsNobodyUp()
    {
        var account = await TwoFactorAccount.AddAsync(h);
        account.Mail.SendAsync(default!, default!, default!, default, default).ReturnsForAnyArgs(new TaskCompletionSource().Task);
        var codes = await account.AddCodesAsync();

        Assert.Equal(TotpCheckOutcome.Passed, await account.SignInAsync(codes[0]).WaitAsync(TimeSpan.FromSeconds(20)));

        Assert.Single(account.Mails());
    }

    public void Dispose() => h.Dispose();
}
