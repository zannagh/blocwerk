// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.AccountChanges;

/// <summary>On a real database: a mailed code keeps its count of tries when several arrive at the same moment.</summary>
[Trait("Db", "Postgres")]
public sealed class PostgresMailedCodeTests
{
    private const int AtOnce = 40;
    private const int Tries = 5;
    private const string Email = "climber@example.test";
    private const string Code = "424242";

    [PostgresFact]
    public async Task OfManyWrongEntriesAtOnce_OnlyTheAllowedOnesAreCompared()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        var hashes = new ComparedHashes();
        var hash = await AddCodeAsync(h, hashes);

        await AtOnceAsync(i => Service(h, hashes).VerifyCodeAsync(EmailVerificationPurpose.PasswordReset, Email, $"{i:D6}"));

        Assert.Equal(Tries, hashes.With(hash));
        var last = await Service(h, hashes).VerifyCodeAsync(EmailVerificationPurpose.PasswordReset, Email, Code);
        Assert.False(last.Success);
    }

    [PostgresFact]
    public async Task TheRightCodeSeveralTimesAtOnce_CountsOnce()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        var hashes = new ComparedHashes();
        await AddCodeAsync(h, hashes);

        var results = await AtOnceAsync(_ => Service(h, hashes).VerifyCodeAsync(EmailVerificationPurpose.PasswordReset, Email, Code));

        Assert.Single(results, r => r.Success);
    }

    /// <summary>New codes do not buy more tries: 100 wrong ones within an hour are the end, a right one costs nothing.</summary>
    [PostgresTheory]
    [InlineData(99, 30, true)]
    [InlineData(100, 30, false)]
    [InlineData(100, 61, true)]
    public async Task WrongEntriesOfEarlierCodes_CountForAnHour(int wrong, int minutesAgo, bool works)
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        var hashes = new ComparedHashes();
        await AddCodeAsync(h, hashes, wrong, minutesAgo);
        var hash = await AddCodeAsync(h, hashes);

        var result = await Service(h, hashes).VerifyCodeAsync(EmailVerificationPurpose.PasswordReset, Email, Code);

        Assert.Equal(works ? EmailVerificationStatus.Success : EmailVerificationStatus.Invalid, result.Status);
        Assert.Equal(works ? 1 : 0, hashes.With(hash));
        await using var db = h.CreateContext();
        Assert.Equal(wrong, await db.EmailVerificationCodes.SumAsync(c => c.AttemptCount));
    }

    private static async Task<VerifyResult[]> AtOnceAsync(Func<int, Task<VerifyResult>> verify) =>
        await Task.WhenAll(Enumerable.Range(0, AtOnce).Select(i => Task.Run(() => verify(i))));

    private static async Task<string> AddCodeAsync(WallTestHarness h, IPasswordService hashes, int wrong = 0, int minutesAgo = 0)
    {
        var made = DateTimeOffset.UtcNow.AddMinutes(-minutesAgo);
        var hash = hashes.Hash(Code);
        await using var db = h.CreateContext();
        db.EmailVerificationCodes.Add(new EmailVerificationCode
        {
            Purpose = EmailVerificationPurpose.PasswordReset,
            Email = Email,
            CodeHash = hash,
            UserId = h.Owner.Id,
            CreatedUtc = made,
            ExpiresUtc = made.AddMinutes(10),
            ConsumedUtc = minutesAgo > 0 ? made.AddMinutes(1) : null,
            AttemptCount = wrong,
        });
        await db.SaveChangesAsync();
        return hash;
    }

    private static EmailVerificationService Service(WallTestHarness h, IPasswordService hashes) =>
        new(h.DbContextFactory, hashes, Substitute.For<IEmailSender>(), NullLogger<EmailVerificationService>.Instance);
}
