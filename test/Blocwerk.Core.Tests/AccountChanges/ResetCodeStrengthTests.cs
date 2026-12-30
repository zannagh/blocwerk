// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.AccountChanges;

/// <summary>
/// A code that sets a password has 8 digits and may be tried 100 times in an hour; the other mailed codes keep 6 digits
/// and 15 tries. Five tries per code for all of them.
/// </summary>
public sealed class ResetCodeStrengthTests : IDisposable
{
    private const string Address = "me@example.test";

    private readonly WallTestHarness h = new();
    private readonly IPasswordService hashes = Substitute.For<IPasswordService>();

    public ResetCodeStrengthTests()
    {
        hashes.Hash(Arg.Any<string>()).Returns("hash");
        hashes.Verify(Arg.Any<string>(), Arg.Any<string>()).Returns(true);
    }

    [Theory]
    [InlineData(EmailVerificationPurpose.PasswordReset, 8)]
    [InlineData(EmailVerificationPurpose.Signup, 6)]
    [InlineData(EmailVerificationPurpose.VerifyEmail, 6)]
    public async Task AMailedCode_HasTheDigitsOfItsPurpose(EmailVerificationPurpose purpose, int digits)
    {
        var mail = Substitute.For<IEmailSender>();
        mail.IsConfigured.Returns(true);

        await Service(mail).IssueCodeAsync(purpose, Address, null);

        var code = (string)Assert.Single(hashes.ReceivedCalls(), c => c.GetMethodInfo().Name == nameof(IPasswordService.Hash)).GetArguments()[0]!;
        Assert.Matches($"^[0-9]{{{digits}}}$", code);
    }

    [Theory]
    [InlineData(EmailVerificationPurpose.PasswordReset, 99, true)]
    [InlineData(EmailVerificationPurpose.PasswordReset, 100, false)]
    [InlineData(EmailVerificationPurpose.VerifyEmail, 14, true)]
    [InlineData(EmailVerificationPurpose.VerifyEmail, 15, false)]
    public async Task WrongTriesWithinAnHour_AreCappedByPurpose(EmailVerificationPurpose purpose, int wrong, bool works)
    {
        await AddCodeAsync(purpose, wrong, minutesAgo: 30);
        await AddCodeAsync(purpose, 0, minutesAgo: 0);

        var result = await Service(Substitute.For<IEmailSender>()).VerifyCodeAsync(purpose, Address, "12345678");

        Assert.Equal(works, result.Success);
    }

    public void Dispose() => h.Dispose();

    private EmailVerificationService Service(IEmailSender mail) =>
        new(h.DbContextFactory, hashes, mail, NullLogger<EmailVerificationService>.Instance);

    private async Task AddCodeAsync(EmailVerificationPurpose purpose, int wrong, int minutesAgo)
    {
        var made = DateTimeOffset.UtcNow.AddMinutes(-minutesAgo);
        await using var db = h.CreateContext();
        db.EmailVerificationCodes.Add(new EmailVerificationCode
        {
            Purpose = purpose,
            Email = Address,
            CodeHash = "hash",
            CreatedUtc = made,
            ExpiresUtc = made.AddMinutes(10),
            ConsumedUtc = minutesAgo > 0 ? made.AddMinutes(1) : null,
            AttemptCount = wrong,
        });
        await db.SaveChangesAsync();
    }
}
