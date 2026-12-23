// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Services;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using NSubstitute;

namespace Blocwerk.Core.Tests.AccountChanges;

/// <summary>An authenticator code that was used once counts for nothing any more, and says so only next to a right password.</summary>
public sealed class UsedAuthenticatorCodeTests : IDisposable
{
    private const string NewPassword = "another-horse-2";
    private const string NewAddress = "new@example.test";

    private readonly WallTestHarness h = new();

    [Theory]
    [InlineData("password")]
    [InlineData("address")]
    [InlineData("proof before deleting")]
    public async Task TheCodeOfTheSignIn_ChangesNothing_AndTheNextOneDoes(string route)
    {
        var account = await TwoFactorAccount.AddAsync(h);
        var code = account.Code();
        Assert.Equal(TotpCheckOutcome.Passed, await account.SignInAsync(code));

        var refusal = await Assert.ThrowsAsync<UsedAuthenticatorCodeException>(() => TryAsync(account, route, code));

        Assert.Equal("This code was already used. Wait for the next one. You didn't use it? Then set a new password.", refusal.Message);
        Assert.True(await account.HasPasswordAsync(TwoFactorAccount.Password));
        Assert.Empty(account.Mail.ReceivedCalls().Where(c => c.GetMethodInfo().Name == nameof(account.Mail.SendAsync)));

        await TryAsync(account, route, account.Code(next: true));
    }

    /// <summary>What a change used up does not sign in either, nor allow a second change.</summary>
    [Fact]
    public async Task ACodeThatProvedAChange_IsUsedUp()
    {
        var account = await TwoFactorAccount.AddAsync(h);
        var code = account.Code();
        Assert.True(await account.Reauth.VerifyAsync(TwoFactorAccount.Password, code));

        await Assert.ThrowsAsync<UsedAuthenticatorCodeException>(() => account.Reauth.VerifyAsync(TwoFactorAccount.Password, code));
        Assert.Equal(TotpCheckOutcome.Replayed, await account.SignInAsync(code));
    }

    /// <summary>Four wrong tries stay four, however often a used code follows; the fifth wrong one blocks.</summary>
    [Fact]
    public async Task AUsedCode_NeitherCountsNorClears()
    {
        var account = await TwoFactorAccount.AddAsync(h);
        var code = account.Code();
        await account.SignInAsync(code);
        await WrongAsync(account, code, times: 4);

        for (var i = 0; i < 3; i++)
        {
            await Assert.ThrowsAsync<UsedAuthenticatorCodeException>(() => account.Reauth.VerifyAsync(TwoFactorAccount.Password, code));
        }

        // The fifth is still counted and compared, the sixth is not.
        Assert.True(account.Throttle.TryCount(account.User.Id));
        Assert.False(account.Throttle.TryCount(account.User.Id));
    }

    /// <summary>Otherwise a used code somebody saw would tell whether a guessed password is right.</summary>
    [Fact]
    public async Task AWrongPassword_WithAUsedCode_GetsTheUsualAnswer()
    {
        var account = await TwoFactorAccount.AddAsync(h);
        var code = account.Code();
        await account.SignInAsync(code);

        var refusal = await Assert.ThrowsAsync<UserFacingException>(() => account.OwnPassword.SetAsync("anna", NewPassword, "wrong", code));

        Assert.StartsWith("That didn't match.", refusal.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("bert", NewPassword)]
    [InlineData("a", NewPassword)]
    [InlineData("anna", "short")]
    public async Task ANameThatIsTaken_OrTooShortAPassword_LeavesTheCodeUnused(string username, string password)
    {
        await using (var db = h.CreateContext())
        {
            db.Users.Add(new User { Identifier = "local__bert", LoginUsername = "bert" });
            await db.SaveChangesAsync();
        }

        var account = await TwoFactorAccount.AddAsync(h);
        var code = account.Code();

        await Assert.ThrowsAsync<UserFacingException>(() => account.OwnPassword.SetAsync(username, password, TwoFactorAccount.Password, code));

        Assert.Null((await account.ReloadAsync()).TotpLastUsedStep);
        await account.OwnPassword.SetAsync("Anna", NewPassword, TwoFactorAccount.Password, code);
        Assert.True(await account.HasPasswordAsync(NewPassword));
    }

    /// <summary>At signing in too: no wrong try, and the wrong ones before it stay counted.</summary>
    [Fact]
    public async Task AtSigningIn_AUsedCodeNeitherCountsNorClears()
    {
        var account = await TwoFactorAccount.AddAsync(h);
        var code = account.Code();
        await account.SignInAsync(code);
        await account.SignInAsync("000000");
        await account.SignInAsync("000000");

        for (var i = 0; i < 6; i++)
        {
            Assert.Equal(TotpCheckOutcome.Replayed, await account.SignInAsync(code));
        }

        Assert.Equal(2, (await account.ReloadAsync()).FailedAuthCount);
        Assert.Equal(TotpCheckOutcome.Passed, await account.SignInAsync(account.Code(next: true)));
        Assert.Equal(0, (await account.ReloadAsync()).FailedAuthCount);
    }

    public void Dispose() => h.Dispose();

    private static async Task WrongAsync(TwoFactorAccount account, string code, int times)
    {
        for (var i = 0; i < times; i++)
        {
            Assert.False(await account.Reauth.VerifyAsync("wrong", code));
        }
    }

    private static async Task TryAsync(TwoFactorAccount account, string route, string code)
    {
        switch (route)
        {
            case "password":
                await account.OwnPassword.SetAsync("anna", NewPassword, TwoFactorAccount.Password, code);
                break;
            case "address":
                Assert.Equal(RecoveryEmailResult.CodeSent, await account.Address.StartAsync(NewAddress, TwoFactorAccount.Password, code));
                break;
            default:
                Assert.True(await account.Reauth.VerifyAsync(TwoFactorAccount.Password, code));
                break;
        }
    }
}
