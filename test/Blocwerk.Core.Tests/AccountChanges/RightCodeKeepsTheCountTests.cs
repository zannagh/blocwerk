// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Services;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;

namespace Blocwerk.Core.Tests.AccountChanges;

/// <summary>
/// Every try counts before it is compared. A right one takes its own count back, also as the fifth, and only one that
/// signs in or changes something clears the wrong ones before it.
/// </summary>
public sealed class RightCodeKeepsTheCountTests : IDisposable
{
    private readonly WallTestHarness h = new();

    [Fact]
    public async Task AfterFourWrongTries_ARightRecoveryCodeSignsIn()
    {
        var account = await TwoFactorAccount.AddAsync(h);
        var codes = await account.AddCodesAsync();
        await account.ChangeAsync(u => u.FailedAuthCount = 4);

        Assert.Equal(TotpCheckOutcome.Passed, await account.SignInAsync(codes[0]));

        Assert.Equal((0, null), await CountAsync(account));
    }

    [Fact]
    public async Task TheLastRecoveryCode_LocksNobodyOut()
    {
        var account = await TwoFactorAccount.AddAsync(h);
        var last = Assert.Single(await account.AddCodesAsync(keep: 1));
        await account.ChangeAsync(u => u.FailedAuthCount = 4);

        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(TotpCheckOutcome.LastRecoveryCode, await account.SignInAsync(last));
        }

        Assert.Equal((4, null), await CountAsync(account));
    }

    [Fact]
    public async Task ACodeThatIsNotCompared_IsNoWrongTry()
    {
        var account = await TwoFactorAccount.AddAsync(h);
        var codes = await account.AddCodesAsync();
        await account.ChangeAsync(u => (u.FailedAuthCount, u.SessionsEndedAt) = (4, DateTimeOffset.UtcNow));

        Assert.Equal(TotpCheckOutcome.Refused, await account.SignInAsync(codes[0]));

        Assert.Equal((4, null), await CountAsync(account));
    }

    [Fact]
    public async Task AUsedCode_AtSwitchingOff_NeitherCountsNorClears()
    {
        var account = await TwoFactorAccount.AddAsync(h);
        var code = account.Code();
        await account.SignInAsync(code);
        for (var i = 0; i < 4; i++)
        {
            Assert.False(await account.Page().DisableTotpAsync("000000"));
        }

        for (var i = 0; i < 3; i++)
        {
            await Assert.ThrowsAsync<UsedAuthenticatorCodeException>(() => account.Page().DisableTotpAsync(code));
        }

        Assert.False(await account.Page().DisableTotpAsync("000000"));
        var refusal = await Assert.ThrowsAsync<UserFacingException>(() => account.Page().DisableTotpAsync(account.Code(next: true)));
        Assert.StartsWith("Too many wrong attempts.", refusal.Message, StringComparison.Ordinal);
    }

    /// <summary>The proof was right each time; it is the name that was refused.</summary>
    [Fact]
    public async Task ANameThatIsTaken_IsNoWrongTry()
    {
        await using (var db = h.CreateContext())
        {
            db.Users.Add(new User { Identifier = "local__bert", LoginUsername = "bert" });
            await db.SaveChangesAsync();
        }

        var account = await TwoFactorAccount.AddAsync(h);
        var code = account.Code();
        for (var i = 0; i < 6; i++)
        {
            await Assert.ThrowsAsync<UserFacingException>(() => account.OwnPassword.SetAsync("bert", "another-horse-2", TwoFactorAccount.Password, code));
        }

        await account.OwnPassword.SetAsync("anna", "another-horse-2", TwoFactorAccount.Password, code);
        Assert.True(await account.HasPasswordAsync("another-horse-2"));
    }

    public void Dispose() => h.Dispose();

    private static async Task<(int Count, DateTimeOffset? Until)> CountAsync(TwoFactorAccount account)
    {
        var user = await account.ReloadAsync();
        return (user.FailedAuthCount, user.LockoutUntil);
    }
}
