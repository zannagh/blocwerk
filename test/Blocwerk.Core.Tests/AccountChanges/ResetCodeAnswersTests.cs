// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.AccountChanges;

/// <summary>What a wrong code answers, for an address with an account and for one without.</summary>
public sealed class ResetCodeAnswersTests : IDisposable
{
    private const string Address = "me@example.test";

    private readonly WallTestHarness h = new();
    private readonly IPasswordService hashes = Substitute.For<IPasswordService>();

    public ResetCodeAnswersTests() => hashes.Hash(Arg.Any<string>()).Returns("hash");

    /// <summary>The same answer and one hash every time, whether the code is live, used up, too old or not there.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData(10)]
    [InlineData(-1)]
    public async Task EveryWrongResetCode_AnswersAndCostsTheSame(int? minutesLeft)
    {
        await AddCodeAsync(EmailVerificationPurpose.PasswordReset, minutesLeft);

        for (var i = 1; i <= 8; i++)
        {
            Assert.Equal(EmailVerificationStatus.Invalid, (await Service().VerifyCodeAsync(EmailVerificationPurpose.PasswordReset, Address, "111111")).Status);
            hashes.Received(i).Verify(Arg.Any<string>(), "111111");
        }
    }

    /// <summary>A code to sign up went to whoever typed the address, so it may say what is wrong with it.</summary>
    [Fact]
    public async Task ACodeToSignUp_StillSaysThatItIsTooOld()
    {
        await AddCodeAsync(EmailVerificationPurpose.Signup, -1);

        Assert.Equal(EmailVerificationStatus.Expired, (await Service().VerifyCodeAsync(EmailVerificationPurpose.Signup, Address, "111111")).Status);
    }

    public void Dispose() => h.Dispose();

    private EmailVerificationService Service() =>
        new(h.DbContextFactory, hashes, Substitute.For<IEmailSender>(), NullLogger<EmailVerificationService>.Instance);

    private async Task AddCodeAsync(EmailVerificationPurpose purpose, int? minutesLeft)
    {
        if (minutesLeft is not { } minutes)
        {
            return;
        }

        await using var db = h.CreateContext();
        db.EmailVerificationCodes.Add(new EmailVerificationCode
        {
            Purpose = purpose,
            Email = Address,
            CodeHash = "live",
            CreatedUtc = DateTimeOffset.UtcNow.AddMinutes(minutes - 10),
            ExpiresUtc = DateTimeOffset.UtcNow.AddMinutes(minutes),
        });
        await db.SaveChangesAsync();
    }
}
