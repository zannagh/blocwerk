// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Reflection;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Web.Access;
using Blocwerk.Web.Components.Pages;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.AccountChanges;

/// <summary>The reset page checks one code at a time and stops asking once its network has none left.</summary>
public class ResetPasswordPageTests
{
    private const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    private readonly IEmailVerificationService codes = Substitute.For<IEmailVerificationService>();
    private readonly TaskCompletionSource<VerifyResult> answer = new();

    public ResetPasswordPageTests() =>
        codes.VerifyCodeAsync(default, default!, default!, default).ReturnsForAnyArgs(answer.Task);

    [Fact]
    public async Task ASecondClickWhileOneRuns_ChecksNothing()
    {
        using var bucket = new CodeEntryBucket(period: TimeSpan.FromHours(1));
        var page = Page(bucket);

        var first = Reset(page);
        await Reset(page);
        await Reset(page);

        Assert.Single(codes.ReceivedCalls());
        answer.SetResult(new VerifyResult(EmailVerificationStatus.Invalid));
        await first;
        Assert.Equal(EmailVerificationService.CodeRefused, Field("_error").GetValue(page));
    }

    [Fact]
    public async Task ANetworkWithoutEntriesLeft_IsToldToWait_AndNothingIsChecked()
    {
        using var bucket = new CodeEntryBucket(burst: 1, period: TimeSpan.FromHours(1));
        Assert.True(bucket.TryAcquire(null));
        var page = Page(bucket);

        await Reset(page);

        Assert.Empty(codes.ReceivedCalls());
        Assert.Contains("from your network", (string)Field("_error").GetValue(page)!);
    }

    private static FieldInfo Field(string name) => typeof(ResetPassword).GetField(name, Any)!;

    private static Task Reset(ResetPassword page) => (Task)typeof(ResetPassword).GetMethod("ResetAsync", Any)!.Invoke(page, null)!;

    private ResetPassword Page(CodeEntryBucket bucket)
    {
        var page = new ResetPassword();
        Set("EmailVerification", codes);
        Set("Entries", new CircuitCodeEntryBudget(new HttpContextAccessor(), bucket, NullLogger<CircuitCodeEntryBudget>.Instance));
        Field("_email").SetValue(page, "climber@example.test");
        Field("_code").SetValue(page, "424242");
        Field("_password").SetValue(page, "correct-horse-1");
        return page;

        void Set(string name, object value) => typeof(ResetPassword).GetProperty(name, Any)!.SetValue(page, value);
    }
}
