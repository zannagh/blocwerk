// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Services;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.DevicePasswordSignIn;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.AccountChanges;

/// <summary>On a real database: signing in keeps its count of tries when several arrive at the same moment.</summary>
[Trait("Db", "Postgres")]
public sealed class PostgresSignInCountTests
{
    private const int AtOnce = 40;
    private const string Password = "correct-horse-1";

    private readonly EphemeralDataProtectionProvider protection = new();
    private readonly ComparedHashes hashes = new();

    [PostgresFact]
    public async Task OfManyWrongPasswordsAtOnce_OnlyFiveAreCompared_AndTheAccountIsLocked()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        var (user, _) = await AddUserAsync(h);

        await AtOnceAsync(() => Check(h).CheckPasswordAsync("anna", "wrong"));

        Assert.Equal(5, hashes.With(user.PasswordHash!));
        Assert.NotNull((await ReloadAsync(h, user)).LockoutUntil);
        Assert.Equal(PasswordCheckOutcome.Failed, (await Check(h).CheckPasswordAsync("anna", Password)).Outcome);
        Assert.Equal(5, hashes.With(user.PasswordHash!));
    }

    [PostgresFact]
    public async Task ARightPasswordBeforeACode_TakesBackOnlyItsOwnCount()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        var (user, _) = await AddUserAsync(h, failures: 4);

        for (var i = 0; i < 3; i++)
        {
            Assert.Equal(PasswordCheckOutcome.TotpRequired, (await Check(h).CheckPasswordAsync("anna", Password)).Outcome);
        }

        var after = await ReloadAsync(h, user);
        Assert.Equal((4, null), (after.FailedAuthCount, after.LockoutUntil));
    }

    [PostgresFact]
    public async Task TheSameAuthenticatorCodeSeveralTimesAtOnce_PassesOnce()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        var (user, secret) = await AddUserAsync(h);
        var code = DevicePasswordSignInTestHost.CodeFor(secret);

        var outcomes = await AtOnceAsync(() => Check(h).CheckTotpAsync(user.Id, code, null));

        Assert.Single(outcomes, o => o.Outcome == TotpCheckOutcome.Passed);
    }

    [PostgresFact]
    public async Task OfManyWrongAuthenticatorCodesAtOnce_OnlyFiveAreChecked()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        var (user, _) = await AddUserAsync(h);

        var outcomes = await AtOnceAsync(() => Check(h).CheckTotpAsync(user.Id, "000", null));

        Assert.Equal(5, outcomes.Count(o => o.Outcome == TotpCheckOutcome.WrongCode));
    }

    private static async Task<T[]> AtOnceAsync<T>(Func<Task<T>> run) =>
        await Task.WhenAll(Enumerable.Range(0, AtOnce).Select(_ => Task.Run(run)));

    private static async Task<User> ReloadAsync(WallTestHarness h, User user)
    {
        await using var db = h.CreateContext();
        return await db.Users.AsNoTracking().SingleAsync(u => u.Id == user.Id);
    }

    private PasswordCredentialCheck Check(WallTestHarness h) => new(
        new PasswordLoginService(h.DbContextFactory, hashes), hashes, new LoginLockoutService(h.DbContextFactory), new TotpService(protection), h.DbContextFactory);

    private async Task<(User User, string Secret)> AddUserAsync(WallTestHarness h, int failures = 0)
    {
        var totp = new TotpService(protection);
        var secret = totp.GenerateSecret();
        var user = new User
        {
            Identifier = $"local__{Guid.NewGuid():N}",
            LoginUsername = "anna",
            PasswordHash = hashes.Hash(Password),
            TotpEnabled = true,
            TotpSecretProtected = totp.Protect(secret),
            FailedAuthCount = failures,
        };
        await using var db = h.CreateContext();
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return (user, secret);
    }
}
