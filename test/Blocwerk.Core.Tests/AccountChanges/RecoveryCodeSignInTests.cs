// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Services;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.SecondFactor;

namespace Blocwerk.Core.Tests.AccountChanges;

/// <summary>A recovery code in place of the authenticator's code, at the second step of signing in.</summary>
public sealed class RecoveryCodeSignInTests : IDisposable
{
    private readonly WallTestHarness h = new();

    [Fact]
    public async Task ACode_SignsInOnce_AndTheOwnerHears()
    {
        var account = await TwoFactorAccount.AddAsync(h);
        var codes = await account.AddCodesAsync();
        await account.ChangeAsync(u => u.FailedAuthCount = 3);

        Assert.Equal(TotpCheckOutcome.Passed, await account.SignInAsync(codes[0].ToLowerInvariant()));

        var user = await account.ReloadAsync();
        Assert.Equal((true, 0, SecondFactorEvent.RecoveryCodeUsed), (user.TotpEnabled, user.FailedAuthCount, user.SecondFactorEvent));
        Assert.NotNull(user.SecondFactorEventAt);
        Assert.Equal(9, await account.CodesLeftAsync());
        var (subject, text) = Assert.Single(account.Mails());
        Assert.Equal("A recovery code was used to sign in", subject);
        Assert.Contains("9 are left.", text);
        Assert.Contains("make new recovery codes", text);

        Assert.Equal(TotpCheckOutcome.WrongCode, await account.SignInAsync(codes[0]));
        Assert.Equal(9, await account.CodesLeftAsync());
    }

    /// <summary>One code does both: signing in and switching off. Nothing of the old authenticator stays.</summary>
    [Fact]
    public async Task WithTheTick_TwoFactorGoesOffInTheSameStep()
    {
        var account = await TwoFactorAccount.AddAsync(h);
        var codes = await account.AddCodesAsync();
        await using (var db = h.CreateContext())
        {
            db.AppleLinks.Add(new AppleLink { UserId = account.User.Id, Subject = "apple-later" });
            await db.SaveChangesAsync();
        }

        Assert.Equal(TotpCheckOutcome.Passed, await account.SignInAsync(codes[0], switchOff: true));

        var user = await account.ReloadAsync();
        Assert.Equal((false, null, null, SecondFactorEvent.SwitchedOffAtSignIn), (user.TotpEnabled, user.TotpSecretProtected, user.TotpLastUsedStep, user.SecondFactorEvent));
        Assert.Equal(0, await account.CodesLeftAsync());
        await using var after = h.CreateContext();
        Assert.Empty(after.AppleLinks.Where(l => l.UserId == account.User.Id));
        var (subject, text) = Assert.Single(account.Mails());
        Assert.Equal("A recovery code was used to sign in and switch two-factor off", subject);
        Assert.Contains("used to sign in to your Blocwerk account, and two-factor authentication was switched off", text);
        Assert.DoesNotContain("make new recovery codes", text);
    }

    [Fact]
    public async Task TheLastCode_IsTakenOnlyWithTheTick()
    {
        var account = await TwoFactorAccount.AddAsync(h);
        var last = Assert.Single(await account.AddCodesAsync(keep: 1));
        await account.ChangeAsync(u => u.FailedAuthCount = 2);

        Assert.Equal(TotpCheckOutcome.LastRecoveryCode, await account.SignInAsync(last));

        Assert.Equal((1, 2), (await account.CodesLeftAsync(), (await account.ReloadAsync()).FailedAuthCount));
        Assert.Empty(account.Mails());
        Assert.Equal(TotpCheckOutcome.Passed, await account.SignInAsync(last, switchOff: true));
        Assert.False((await account.ReloadAsync()).TotpEnabled);
    }

    /// <summary>After a lost key ring no authenticator works; the recovery codes are the way in.</summary>
    [Theory]
    [InlineData("unreadable")]
    [InlineData(null)]
    public async Task ASecretNobodyCanRead_StopsNoRecoveryCode(string? secret)
    {
        var account = await TwoFactorAccount.AddAsync(h);
        var codes = await account.AddCodesAsync();
        await account.ChangeAsync(u => u.TotpSecretProtected = secret);

        Assert.Equal(TotpCheckOutcome.Refused, await account.SignInAsync(account.Code()));
        Assert.Equal(TotpCheckOutcome.Passed, await account.SignInAsync(codes[0]));
    }

    [Theory]
    [InlineData("locked")]
    [InlineData("sessions ended")]
    [InlineData("suspended")]
    [InlineData("two-factor off")]
    public async Task ARightCodeThatMayNotSignIn_StaysUnused(string why)
    {
        var account = await TwoFactorAccount.AddAsync(h);
        var codes = await account.AddCodesAsync();
        await account.ChangeAsync(u =>
        {
            u.LockoutUntil = why == "locked" ? DateTimeOffset.UtcNow.AddMinutes(5) : null;
            u.SessionsEndedAt = why == "sessions ended" ? DateTimeOffset.UtcNow : null;
            u.SuspendedAt = why == "suspended" ? DateTimeOffset.UtcNow : null;
            u.TotpEnabled = why != "two-factor off";
        });

        Assert.Equal(TotpCheckOutcome.Refused, await account.SignInAsync(codes[0], switchOff: true));

        Assert.Equal(10, await account.CodesLeftAsync());
        Assert.Empty(account.Mails());
    }

    /// <summary>Somebody who mistypes a code from paper is not locked out; somebody who guesses is, as with passwords.</summary>
    [Fact]
    public async Task OnlyWhatCouldBeACode_CountsAsAWrongTry()
    {
        var account = await TwoFactorAccount.AddAsync(h);
        var codes = await account.AddCodesAsync();
        for (var i = 0; i < 6; i++)
        {
            Assert.Equal(TotpCheckOutcome.Malformed, await account.SignInAsync(codes[0][..^1]));
        }

        Assert.Equal(TotpCheckOutcome.Malformed, await account.SignInAsync(account.Code(), switchOff: true));
        Assert.Equal(0, (await account.ReloadAsync()).FailedAuthCount);
        for (var i = 0; i < 5; i++)
        {
            Assert.Equal(TotpCheckOutcome.WrongCode, await account.SignInAsync(RecoveryCodeFormat.New()));
        }

        Assert.Equal(TotpCheckOutcome.Refused, await account.SignInAsync(codes[0]));
        Assert.Equal(10, await account.CodesLeftAsync());
    }

    [Fact]
    public async Task SomebodyElsesCode_IsWrong()
    {
        var account = await TwoFactorAccount.AddAsync(h);
        await account.AddCodesAsync();
        string theirs;
        await using (var db = h.CreateContext())
        {
            var other = new User { Identifier = "local__other" };
            db.Users.Add(other);
            await db.SaveChangesAsync();
            theirs = (await SecondFactorRows.ReplaceCodesAsync(db, other.Id))[0];
        }

        Assert.Equal(TotpCheckOutcome.WrongCode, await account.SignInAsync(theirs));
    }

    /// <summary>It stands in for the authenticator in two places only.</summary>
    [Fact]
    public async Task ARecoveryCode_ProvesNoOtherChange()
    {
        var account = await TwoFactorAccount.AddAsync(h);
        var codes = await account.AddCodesAsync();

        Assert.False(await account.Reauth.VerifyAsync(TwoFactorAccount.Password, codes[0]));
        Assert.Null(await account.RecoveryCodes.MakeAsync(TwoFactorAccount.Password, codes[1]));

        Assert.Equal(10, await account.CodesLeftAsync());
    }

    public void Dispose() => h.Dispose();
}
