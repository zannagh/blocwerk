// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.RegularExpressions;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.AccountChanges;

/// <summary>Real addresses get from the sign-up code to an account that is found by what was typed.</summary>
public sealed partial class SignupPathTests : IDisposable
{
    private readonly WallTestHarness h = new();
    private readonly IEmailSender mail = Substitute.For<IEmailSender>();

    public SignupPathTests() => mail.IsConfigured.Returns(true);

    [Fact]
    public Task APlusAddress_SignsUp() => SignsUpAsync("x+tag@y.example", "x+tag@y.example");

    [Theory]
    [InlineData("müller@exämple.example")]
    [InlineData("müller@xn--exmple-cua.example")]
    public Task AnInternationalDomain_SignsUp(string typed) => SignsUpAsync(typed, "müller@xn--exmple-cua.example");

    public void Dispose() => h.Dispose();

    [GeneratedRegex("[0-9]{6}")]
    private static partial Regex SixDigits();

    private async Task SignsUpAsync(string typed, string recipient)
    {
        var passwords = new PasswordService();
        var codes = new EmailVerificationService(h.DbContextFactory, passwords, mail, NullLogger<EmailVerificationService>.Instance);
        var logins = new PasswordLoginService(h.DbContextFactory, passwords);

        var issued = await codes.IssueCodeAsync(EmailVerificationPurpose.Signup, typed, null);
        Assert.Equal(EmailVerificationStatus.Success, issued.Status);
        var sent = Assert.Single(mail.ReceivedCalls(), c => c.GetMethodInfo().Name == nameof(IEmailSender.SendAsync));
        Assert.Equal(recipient, sent.GetArguments()[0]);

        var code = SixDigits().Match((string)sent.GetArguments()[3]!).Value;
        Assert.True((await codes.VerifyCodeAsync(EmailVerificationPurpose.Signup, typed, code)).Success);
        var created = await logins.CreateLocalUserAsync("anna", "correct-horse-1", typed, acceptedTerms: true);
        Assert.Equal(LocalUserCreateStatus.Created, created.Status);
        Assert.Equal(created.User!.Id, (await logins.FindByEmailAsync(typed))?.Id);
    }
}
