// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Reflection;
using Blocwerk.Authentication.Services;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Pages;
using Blocwerk.Web.Components.Shared.ProfilePanes;
using NSubstitute;

namespace Blocwerk.Core.Tests.AccountChanges;

/// <summary>Once a code's tries are used up a new code may be refused too, so the pages name the wait.</summary>
public class TriesUsedUpSentenceTests
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    [Fact]
    public async Task SigningUp_NamesTheWait()
    {
        var codes = Substitute.For<IEmailVerificationService>();
        codes.VerifyCodeAsync(default, default!, default!, default)
            .ReturnsForAnyArgs(new VerifyResult(EmailVerificationStatus.TooManyAttempts));
        var page = new Signup();
        typeof(Signup).GetProperty("EmailVerification", Any)!.SetValue(page, codes);
        typeof(Signup).GetField("_code", Any)!.SetValue(page, "424242");

        await (Task)typeof(Signup).GetMethod("CreateAsync", Any)!.Invoke(page, null)!;

        Assert.Contains("it can take an hour or longer", (string)typeof(Signup).GetField("_error", Any)!.GetValue(page)!);
    }

    [Fact]
    public void TheProfilesEmailCard_NamesTheWait()
    {
        var sentence = typeof(ProfileEmailCard).GetMethod("Sentence", Any)!.Invoke(new ProfileEmailCard(), [RecoveryEmailResult.TooManyAttempts]);

        Assert.Contains("it can take an hour or longer", (string)sentence!);
    }
}
