// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Services;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.SecondFactor;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests.AccountChanges;

/// <summary>
/// Two requests about one account's recovery codes at the same moment, on PostgreSQL. A third connection holds the
/// account's row until both wait for it, so they really meet.
/// </summary>
[Trait("Db", "Postgres")]
public sealed class PostgresRecoveryCodeTests : IDisposable
{
    private readonly PostgresTestDatabase database = PostgresTestDatabase.Create();
    private readonly WallTestHarness h;

    public PostgresRecoveryCodeTests() => h = new WallTestHarness(database);

    [PostgresFact]
    public async Task TheSameCodeTwiceAtOnce_SignsInOnce()
    {
        var account = await TwoFactorAccount.AddAsync(h, lockout: UncountedTries());
        var codes = await account.AddCodesAsync();

        var outcomes = await TogetherAsync(account, () => account.SignInAsync(codes[0]), () => account.SignInAsync(codes[0]));

        Assert.Equal([TotpCheckOutcome.Passed, TotpCheckOutcome.WrongCode], outcomes.Order());
        Assert.Equal(9, await account.CodesLeftAsync());
    }

    [PostgresFact]
    public async Task TheLastTwoCodesAtOnce_LeaveOne()
    {
        var account = await TwoFactorAccount.AddAsync(h, lockout: UncountedTries());
        var codes = await account.AddCodesAsync(keep: 2);

        var outcomes = await TogetherAsync(account, () => account.SignInAsync(codes[0]), () => account.SignInAsync(codes[1]));

        Assert.Equal([TotpCheckOutcome.Passed, TotpCheckOutcome.LastRecoveryCode], outcomes.Order());
        Assert.Equal(1, await account.CodesLeftAsync());
    }

    [PostgresFact]
    public async Task NewCodesInTwoTabs_AreTenAndNeverTwenty()
    {
        var account = await TwoFactorAccount.AddAsync(h);
        await account.AddCodesAsync();

        var made = await TogetherAsync(account, () => MakeAsync(account, account.Code()), () => MakeAsync(account, account.Code(next: true)));

        Assert.Contains(true, made);
        Assert.Equal(10, await account.CodesLeftAsync());
    }

    [PostgresFact]
    public async Task NewCodesBesideSwitchingOff_LeaveNoneBehind()
    {
        var account = await TwoFactorAccount.AddAsync(h);
        var codes = await account.AddCodesAsync();

        var done = await TogetherAsync(
            account,
            () => MakeAsync(account, account.Code()),
            async () => await account.SignInAsync(codes[0], switchOff: true) == TotpCheckOutcome.Passed);

        // Whichever came first: codes without two-factor would work again once it is switched on.
        var user = await account.ReloadAsync();
        Assert.Contains(true, done);
        Assert.Equal(user.TotpEnabled ? 10 : 0, await account.CodesLeftAsync());
    }

    [PostgresFact]
    public async Task OfManyWrongCodesAtOnce_OnlyFiveAreCompared_AndTheRightOneWaits()
    {
        var account = await TwoFactorAccount.AddAsync(h);
        var codes = await account.AddCodesAsync();

        var outcomes = await Task.WhenAll(Enumerable.Range(0, 40).Select(_ => Task.Run(() => account.SignInAsync(RecoveryCodeFormat.New()))));

        Assert.Equal(5, outcomes.Count(o => o == TotpCheckOutcome.WrongCode));
        Assert.Equal(TotpCheckOutcome.Refused, await account.SignInAsync(codes[0]));
        Assert.Equal(10, await account.CodesLeftAsync());
    }

    public void Dispose() => h.Dispose();

    // Counting a try writes the account's row too, before the code is looked at: the two would meet there, one after the
    // other, and not at the lock around the code.
    private static ILoginLockoutService UncountedTries()
    {
        var lockout = Substitute.For<ILoginLockoutService>();
        lockout.TryCountAsync(Arg.Any<Guid>()).Returns(true);
        return lockout;
    }

    private static async Task<bool> MakeAsync(TwoFactorAccount account, string code)
    {
        try
        {
            return await account.RecoveryCodes.MakeAsync(TwoFactorAccount.Password, code) is not null;
        }
        catch (UsedAuthenticatorCodeException)
        {
            return false;
        }
    }

    private async Task<T[]> TogetherAsync<T>(TwoFactorAccount account, Func<Task<T>> one, Func<Task<T>> other)
    {
        await using var db = h.CreateContext();
        await using var holding = await db.Database.BeginTransactionAsync();
        await SecondFactorRows.LockAsync(db, account.User.Id);
        var both = Task.WhenAll(Task.Run(one), Task.Run(other));
        await RowWaits.UntilAsync(h, 2);
        await holding.CommitAsync();
        return await both;
    }
}
