// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Security.Claims;
using Blocwerk.Authentication.Services;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Configuration;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.DevicePasswordSignIn;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http;
using NSubstitute;

namespace Blocwerk.Core.Tests.AccountChanges;

/// <summary>On a real database: what a signed-in person proves again keeps its count when several tries arrive at the same moment.</summary>
[Trait("Db", "Postgres")]
public sealed class PostgresProofCountTests
{
    private const int AtOnce = 40;
    private const string Password = "correct-horse-1";

    private readonly EphemeralDataProtectionProvider protection = new();
    private readonly AccountReauthThrottle throttle = new();
    private readonly ComparedHashes hashes = new();

    [PostgresFact]
    public async Task OfManyWrongProofsAtOnce_OnlyFiveAreCompared_AndTheRightOneWaits()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        var (user, _) = await AddUserAsync(h, totpOn: false);

        await AtOnceAsync(() => Proof(h, user).VerifyAsync("wrong", null));

        Assert.Equal(5, hashes.With(user.PasswordHash!));
        Assert.False(await Proof(h, user).VerifyAsync(Password, null));
    }

    [PostgresFact]
    public async Task OfManyWrongPasswordsForTwoFactorAtOnce_OnlyFiveAreCompared()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        var (user, _) = await AddUserAsync(h, totpOn: false);

        await AtOnceAsync(() => Record.ExceptionAsync(() => Page(h, user).BeginTotpEnrollmentAsync("wrong")));

        Assert.Equal(5, hashes.With(user.PasswordHash!));
    }

    [PostgresFact]
    public async Task OfManyWrongCodesForSwitchingOffAtOnce_OnlyFiveAreChecked()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        var (user, _) = await AddUserAsync(h, totpOn: true);

        // Checking a code is over in no time; here it takes long enough for the tries to meet.
        var slow = Substitute.For<ITotpService>();
        slow.Unprotect(Arg.Any<string>()).Returns("secret");
        slow.Verify(Arg.Any<string>(), Arg.Any<string>(), out Arg.Any<long>()).Returns(_ =>
        {
            Thread.Sleep(200);
            return false;
        });

        var refusals = await AtOnceAsync(() => Record.ExceptionAsync(() => Page(h, user, slow).DisableTotpAsync("000000")));

        // A checked wrong code answers false; one over the limit is refused with a sentence.
        Assert.Equal(5, refusals.Count(e => e is null));
        Assert.All(refusals.Where(e => e is not null), e => Assert.IsType<UserFacingException>(e));
    }

    [PostgresFact]
    public async Task ARightProof_ClearsTheCount()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        var (user, secret) = await AddUserAsync(h, totpOn: true);

        // A code works once, so the second round proves itself with the next one.
        foreach (var next in new[] { false, true })
        {
            var code = DevicePasswordSignInTestHost.CodeFor(secret, next);
            for (var i = 0; i < 4; i++)
            {
                Assert.False(await Proof(h, user).VerifyAsync("wrong", code));
            }

            Assert.True(await Proof(h, user).VerifyAsync(Password, code));
        }
    }

    private static async Task<T[]> AtOnceAsync<T>(Func<Task<T>> run) =>
        await Task.WhenAll(Enumerable.Range(0, AtOnce).Select(_ => Task.Run(run)));

    private CurrentUserService Page(WallTestHarness h, User user, ITotpService? totp = null)
    {
        var accessor = Substitute.For<IHttpContextAccessor>();
        accessor.HttpContext.Returns(new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim(ClaimTypes.NameIdentifier, "anna"), new Claim(ClaimTypes.Name, "anna"), new Claim("uid", user.Id.ToString())], "Cookies")),
        });
        return new CurrentUserService(
            new BlocwerkSettings(),
            h.DbContextFactory,
            new PasswordLoginService(h.DbContextFactory, hashes),
            totp ?? new TotpService(protection),
            accessor: accessor,
            throttle: throttle);
    }

    private AccountReauthService Proof(WallTestHarness h, User user) => new(
        Page(h, user), h.DbContextFactory, hashes, new TotpService(protection), new AccountReauthTicketStore(), throttle, new BlocwerkSettings());

    private async Task<(User User, string Secret)> AddUserAsync(WallTestHarness h, bool totpOn)
    {
        var totp = new TotpService(protection);
        var secret = totp.GenerateSecret();
        var user = new User
        {
            Identifier = $"local__{Guid.NewGuid():N}",
            LoginUsername = "anna",
            PasswordHash = hashes.Hash(Password),
            TotpEnabled = totpOn,
            TotpSecretProtected = totpOn ? totp.Protect(secret) : null,
        };
        await using var db = h.CreateContext();
        db.Users.Add(user);
        await db.SaveChangesAsync();
        return (user, secret);
    }
}
