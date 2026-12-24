// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Services;
using NSubstitute;

namespace Blocwerk.Core.Tests.AccountChanges;

/// <summary>The same authenticator code in two requests at the same moment: on PostgreSQL only one of them gets the row.</summary>
[Trait("Db", "Postgres")]
public sealed class PostgresUsedCodeTests
{
    [PostgresFact]
    public async Task TheSameCodeTwiceAtOnce_SignsInOnce()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        using var both = new Barrier(2);
        var account = await TwoFactorAccount.AddAsync(h, totp => Together(totp, both));
        var code = account.Code();

        var outcomes = await Task.WhenAll(Task.Run(() => account.SignInAsync(code)), Task.Run(() => account.SignInAsync(code)));

        Assert.Equal([TotpCheckOutcome.Passed, TotpCheckOutcome.Replayed], outcomes.Order());
    }

    [PostgresFact]
    public async Task TheSameCodeForASignInAndANewPassword_DoesOneOfThem()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        using var both = new Barrier(2);
        var account = await TwoFactorAccount.AddAsync(h, totp => Together(totp, both));
        var code = account.Code();

        var signIn = Task.Run(() => account.SignInAsync(code));
        var change = Task.Run(async () =>
        {
            try
            {
                await account.OwnPassword.SetAsync("anna", "another-horse-2", TwoFactorAccount.Password, code);
                return true;
            }
            catch (UsedAuthenticatorCodeException)
            {
                return false;
            }
        });

        var (signedIn, changed) = (await signIn == TotpCheckOutcome.Passed, await change);
        Assert.NotEqual(signedIn, changed);
        Assert.Equal(changed, await account.HasPasswordAsync("another-horse-2"));
    }

    // Both requests have read the account and found the code right before either goes on.
    private static ITotpService Together(ITotpService real, Barrier both)
    {
        var totp = Substitute.For<ITotpService>();
        totp.Unprotect(Arg.Any<string>()).Returns(c => real.Unprotect(c.Arg<string>()));
        totp.Verify(Arg.Any<string>(), Arg.Any<string>(), out Arg.Any<long>()).Returns(c =>
        {
            var right = real.Verify(c.ArgAt<string>(0), c.ArgAt<string>(1), out var step);
            c[2] = step;
            Assert.True(both.SignalAndWait(TimeSpan.FromSeconds(30)), "The other request never got to its code.");
            return right;
        });
        return totp;
    }
}
