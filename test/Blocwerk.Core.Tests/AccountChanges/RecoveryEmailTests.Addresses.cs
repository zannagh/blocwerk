// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Reflection;
using Blocwerk.Authentication.Services;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Shared.ProfilePanes;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.AccountChanges;

/// <summary>A new address has to be a bare one; an account that has another kind of text stored keeps its way in.</summary>
public sealed partial class RecoveryEmailTests
{
    private const string Named = "name <old@example.test>";

    [Theory]
    [MemberData(nameof(EmailAddressRuleTests.Refused), MemberType = typeof(EmailAddressRuleTests))]
    public async Task ARefusedText_IsNoNewAddress(string text)
    {
        await AddUserAsync(withPassword: true);

        Assert.Equal(RecoveryEmailResult.WrongCode, await Service().StartAsync(text, Password, null));
        Assert.Empty(mail.ReceivedCalls().Where(c => c.GetMethodInfo().Name == "SendAsync"));
    }

    [Fact]
    public async Task ANetworkWithoutCodesLeft_IsNamed_AndTheAddressStays()
    {
        var user = await AddUserAsync(withPassword: true);
        var limit = Substitute.For<ISignupCodeLimit>();
        limit.Refusal(EmailVerificationPurpose.VerifyEmail).Returns(EmailVerificationStatus.TooManyFromNetwork);

        var result = await Service(limit).StartAsync(New, Password, null);

        Assert.Equal(RecoveryEmailResult.TooManyFromNetwork, result);
        Assert.Null(CodeSentTo(New));
        Assert.Equal(Old, (await ReloadAsync(user)).Email);
        var sentence = typeof(ProfileEmailCard).GetMethod("Sentence", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(new ProfileEmailCard(), [result]);
        Assert.Contains("from your network", (string)sentence!);
    }

    [Fact]
    public async Task AStoredOlderForm_GetsItsResetCode_AndCanMoveToABareAddress()
    {
        var user = await AddUserAsync(withPassword: true, email: Named);
        var codes = new EmailVerificationService(h.DbContextFactory, new PasswordService(), mail, NullLogger<EmailVerificationService>.Instance);

        var issued = await codes.IssueCodeAsync(EmailVerificationPurpose.PasswordReset, Named, user.Id);
        Assert.Equal(EmailVerificationStatus.Success, issued.Status);
        var verified = await codes.VerifyCodeAsync(EmailVerificationPurpose.PasswordReset, Named, CodeSentTo(Named)!);
        Assert.Equal(user.Id, verified.UserId);

        var service = Service();
        Assert.Equal(RecoveryEmailResult.CodeSent, await service.StartAsync(New, Password, null));
        Assert.Equal(RecoveryEmailResult.Saved, await service.ConfirmAsync(CodeSentTo(New)!));
        Assert.Equal(New, (await ReloadAsync(user)).Email);
    }
}
