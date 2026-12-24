// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Collections;
using System.Reflection;
using Blocwerk.Authentication.Services;
using Blocwerk.Core.Services;

namespace Blocwerk.Core.Tests.AccountChanges;

/// <summary>What the pages say about the wait is what the two counts do.</summary>
public sealed class WrongTryLimitTests : IDisposable
{
    private const int SaidTries = 5;
    private static readonly TimeSpan SaidWait = TimeSpan.FromMinutes(15);

    private readonly WallTestHarness h = new();

    [Fact]
    public void TheSentences_SayFiveTriesAndFifteenMinutes()
    {
        Assert.Equal("After five wrong tries you have to wait 15 minutes.", WrongTryLimit.Sentence);
        Assert.Equal("If there were five wrong tries before, you still have to wait 15 minutes.", WrongTryLimit.AfterReset);
    }

    [Fact]
    public async Task SigningIn_TakesFiveTries_ThenWaitsFifteenMinutes()
    {
        var account = await TwoFactorAccount.AddAsync(h);
        var lockout = new LoginLockoutService(h.DbContextFactory);
        for (var i = 0; i < SaidTries; i++)
        {
            Assert.True(await lockout.TryCountAsync(account.User.Id));
        }

        Assert.False(await lockout.TryCountAsync(account.User.Id));
        AssertWait((await account.ReloadAsync()).LockoutUntil!.Value);
    }

    [Fact]
    public void ProvingItAgain_TakesFiveTries_ThenWaitsFifteenMinutes()
    {
        var throttle = new AccountReauthThrottle();
        var person = Guid.NewGuid();
        for (var i = 0; i < SaidTries; i++)
        {
            Assert.True(throttle.TryCount(person));
        }

        Assert.False(throttle.TryCount(person));
        var counts = (IDictionary)typeof(AccountReauthThrottle).GetField("failures", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(throttle)!;
        AssertWait(Assert.IsType<AccountReauthFailures>(counts.Values.Cast<object>().Single()).WindowEndsAt);
    }

    /// <summary>A mailed code proves the address, not the second factor: a reset must not give new tries at that.</summary>
    [Fact]
    public async Task ANewPasswordByMail_DoesNotEndTheWait()
    {
        var account = await TwoFactorAccount.AddAsync(h);
        var until = DateTimeOffset.UtcNow.AddMinutes(9);
        await account.ChangeAsync(u => (u.FailedAuthCount, u.LockoutUntil) = (SaidTries, until));

        await new PasswordLoginService(h.DbContextFactory, new PasswordService()).ResetPasswordAsync(account.User.Id, "another-horse-2");

        var now = await account.ReloadAsync();
        Assert.True(await account.HasPasswordAsync("another-horse-2"));
        Assert.Equal((SaidTries, until), (now.FailedAuthCount, now.LockoutUntil));
    }

    public void Dispose() => h.Dispose();

    private static void AssertWait(DateTimeOffset until) =>
        Assert.Equal(DateTimeOffset.UtcNow + SaidWait, until, TimeSpan.FromSeconds(30));
}
