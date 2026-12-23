// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Services;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Enums;
using Blocwerk.Core.SecondFactor;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.DevicePasswordSignIn;

namespace Blocwerk.Core.Tests.AccountChanges;

/// <summary>Switching two-factor on gives ten codes, and one of them with the password switches it off.</summary>
public sealed class RecoveryCodeSwitchOffTests : IDisposable
{
    private readonly WallTestHarness h = new();

    [Fact]
    public async Task ARecoveryCodeAndThePassword_SwitchItOff_AndOldCodesNeverComeBack()
    {
        var (account, page, codes) = await SwitchedOnAsync();
        Assert.Equal(10, codes.Count);

        Assert.False(await page.DisableTotpAsync(codes[0]));
        Assert.False(await page.DisableTotpAsync(codes[0], "wrong"));
        Assert.False(await page.DisableTotpAsync(RecoveryCodeFormat.New(), TwoFactorAccount.Password));
        await Assert.ThrowsAsync<MalformedCodeException>(() => page.DisableTotpAsync(codes[0][..^1], TwoFactorAccount.Password));
        Assert.Equal((true, 10), ((await account.ReloadAsync()).TotpEnabled, await account.CodesLeftAsync()));

        Assert.True(await page.DisableTotpAsync(codes[0], TwoFactorAccount.Password));

        var user = await account.ReloadAsync();
        Assert.Equal((false, null, SecondFactorEvent.SwitchedOff), (user.TotpEnabled, user.TotpSecretProtected, user.SecondFactorEvent));
        Assert.Equal(0, await account.CodesLeftAsync());
        Assert.Equal(["Two-factor authentication was switched on", "Two-factor authentication was switched off"], account.Mails().Select(m => m.Subject));
        Assert.DoesNotContain("sign in to your", account.Mails()[1].Text);

        await SwitchOnAsync(page);
        Assert.False(await page.DisableTotpAsync(codes[1], TwoFactorAccount.Password));
        Assert.Equal(10, await account.CodesLeftAsync());
    }

    /// <summary>Somebody with the password and two codes could otherwise end with their own authenticator, untold.</summary>
    [Fact]
    public async Task SwitchingItOnAgain_IsToldToo()
    {
        var account = await TwoFactorAccount.AddAsync(h);
        var codes = await account.AddCodesAsync();
        var page = account.Page();
        Assert.True(await page.DisableTotpAsync(codes[0], TwoFactorAccount.Password));

        var enrolment = await page.BeginTotpEnrollmentAsync(TwoFactorAccount.Password);
        Assert.Null(await page.ConfirmTotpAsync("000000"));
        Assert.Equal(SecondFactorEvent.SwitchedOff, (await account.ReloadAsync()).SecondFactorEvent);
        Assert.NotNull(await page.ConfirmTotpAsync(DevicePasswordSignIn.DevicePasswordSignInTestHost.CodeFor(enrolment.Secret)));

        Assert.Equal(SecondFactorEvent.SwitchedOn, (await account.ReloadAsync()).SecondFactorEvent);
        var (subject, text) = account.Mails()[^1];
        Assert.Equal("Two-factor authentication was switched on", subject);
        Assert.Contains("write to info@blocwerk.app", text, StringComparison.Ordinal);
        Assert.Equal(2, account.Mails().Count);
    }

    /// <summary>Password and code are one try: five of them, whichever was wrong, make it wait.</summary>
    [Fact]
    public async Task FiveWrongPasswordsNextToARightRecoveryCode_MakeSwitchingOffWait()
    {
        var (account, page, codes) = await SwitchedOnAsync();
        for (var i = 0; i < 5; i++)
        {
            Assert.False(await page.DisableTotpAsync(codes[0], "wrong"));
        }

        await Assert.ThrowsAsync<UserFacingException>(() => page.DisableTotpAsync(codes[0], TwoFactorAccount.Password));

        Assert.Equal((true, 10), ((await account.ReloadAsync()).TotpEnabled, await account.CodesLeftAsync()));
    }

    [Fact]
    public async Task ASecretNobodyCanRead_StopsNoRecoveryCodeFromSwitchingOff()
    {
        var (account, page, codes) = await SwitchedOnAsync();
        await account.ChangeAsync(u => u.TotpSecretProtected = "unreadable");

        Assert.True(await page.DisableTotpAsync(codes[0], TwoFactorAccount.Password));
    }

    public void Dispose() => h.Dispose();

    private static async Task<IReadOnlyList<string>> SwitchOnAsync(CurrentUserService page)
    {
        var enrolment = await page.BeginTotpEnrollmentAsync(TwoFactorAccount.Password);
        var codes = await page.ConfirmTotpAsync(DevicePasswordSignInTestHost.CodeFor(enrolment.Secret));
        Assert.NotNull(codes);
        return codes;
    }

    private async Task<(TwoFactorAccount Account, CurrentUserService Page, IReadOnlyList<string> Codes)> SwitchedOnAsync()
    {
        var account = await TwoFactorAccount.AddAsync(h);
        await account.ChangeAsync(u => (u.TotpEnabled, u.TotpSecretProtected) = (false, null));
        var page = account.Page();
        return (account, page, await SwitchOnAsync(page));
    }
}
