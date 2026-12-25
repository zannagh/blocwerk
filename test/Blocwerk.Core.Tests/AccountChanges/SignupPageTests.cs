// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Reflection;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Enums;
using Blocwerk.Web.Components.Pages;
using NSubstitute;

namespace Blocwerk.Core.Tests.AccountChanges;

/// <summary>The sign-up page says why no code is sent.</summary>
public class SignupPageTests
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    [Theory]
    [InlineData(EmailVerificationStatus.TooManyFromNetwork, "from your network")]
    [InlineData(EmailVerificationStatus.TooManySignups, "you can sign in as usual")]
    public async Task ALimit_IsSaidInWords(EmailVerificationStatus status, string words)
    {
        var logins = Substitute.For<IPasswordLoginService>();
        logins.IsUsernameAvailableAsync(default!).ReturnsForAnyArgs(true);
        var codes = Substitute.For<IEmailVerificationService>();
        codes.IssueCodeAsync(default, default!, default, default).ReturnsForAnyArgs(new IssueResult(status));
        var page = new Signup();
        Set("PasswordLogin", logins);
        Set("EmailVerification", codes);
        Field("_username").SetValue(page, "anna");
        Field("_email").SetValue(page, "anna@example.test");
        Field("_password").SetValue(page, "correct-horse-1");
        Field("_acceptedTerms").SetValue(page, true);

        await (Task)typeof(Signup).GetMethod("SendCodeAsync", Any)!.Invoke(page, null)!;

        Assert.Contains(words, (string)Field("_error").GetValue(page)!);

        void Set(string name, object value) => typeof(Signup).GetProperty(name, Any)!.SetValue(page, value);
    }

    private static FieldInfo Field(string name) => typeof(Signup).GetField(name, Any)!;
}
