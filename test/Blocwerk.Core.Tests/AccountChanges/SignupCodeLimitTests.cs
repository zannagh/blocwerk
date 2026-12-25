// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using System.Runtime.CompilerServices;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Web.Access;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.AccountChanges;

/// <summary>How many codes to new addresses are mailed to one network, how many sign-up codes over all, and which text a code goes to.</summary>
public sealed class SignupCodeLimitTests : IDisposable
{
    private static readonly TimeSpan NoRefill = TimeSpan.FromHours(1);

    private readonly WallTestHarness h = new();
    private readonly IEmailSender mail = Substitute.For<IEmailSender>();
    private readonly IPasswordService hashes = Substitute.For<IPasswordService>();

    public SignupCodeLimitTests()
    {
        mail.IsConfigured.Returns(true);
        hashes.Hash(Arg.Any<string>()).Returns("hash");
        hashes.Verify(Arg.Any<string>(), Arg.Any<string>()).Returns(true);
    }

    // The code service does without a limit that nobody registered, so a lost line would show nowhere else.
    [Theory]
    [InlineData("AddSingleton(new Access.SignupCodeBuckets())")]
    [InlineData("AddScoped<Access.CircuitSignupCodeLimit>()")]
    [InlineData("AddScoped<Blocwerk.Core.Abstractions.ISignupCodeLimit>(sp => sp.GetRequiredService<Access.CircuitSignupCodeLimit>())")]
    [InlineData("AddScoped<CircuitHandler>(sp => sp.GetRequiredService<Access.CircuitSignupCodeLimit>())")]
    public void TheWebsite_RegistersTheLimit(string registration) =>
        Assert.Contains(registration, File.ReadAllText(Path.Combine(RepoRoot(), "src", "Blocwerk.Web", "Program.cs")));

    [Theory]
    [MemberData(nameof(EmailAddressRuleTests.Refused), MemberType = typeof(EmailAddressRuleTests))]
    public async Task ARefusedText_GetsNoSignupCode(string text)
    {
        Assert.Equal(EmailVerificationStatus.Invalid, await AskAsync(null, text));
        Assert.Empty(Sent());
    }

    [Fact]
    public async Task TwoSpellingsOfOneDomain_ShareOneLimit()
    {
        Assert.Equal(EmailVerificationStatus.Success, await AskAsync(null, "x@exämple.example"));
        Assert.Equal(EmailVerificationStatus.Throttled, await AskAsync(null, "x@xn--exmple-cua.example"));
        Assert.Equal("x@xn--exmple-cua.example", Assert.Single(Sent()));
    }

    [Fact]
    public async Task OneNetwork_GetsItsNumberOfCodes_AndAnotherGoesOn()
    {
        using var buckets = new SignupCodeBuckets(period: NoRefill);
        for (var i = 0; i < SignupCodeBuckets.PerNetwork; i++)
        {
            Assert.Equal(EmailVerificationStatus.Success, await AskAsync(Page(buckets, "10.0.0.9"), $"a{i}@y.example"));
        }

        Assert.Equal(EmailVerificationStatus.TooManyFromNetwork, await AskAsync(Page(buckets, "10.0.0.9"), "late@y.example"));
        Assert.Equal(EmailVerificationStatus.Success, await AskAsync(Page(buckets, "10.0.0.10"), "other@y.example"));
        await using var db = h.CreateContext();
        Assert.False(await db.EmailVerificationCodes.AnyAsync(c => c.Email == "late@y.example"));
        Assert.DoesNotContain("late@y.example", Sent());
    }

    [Fact]
    public async Task ARefusedOrThrottledAsk_CostsTheNetworkNothing()
    {
        using var buckets = new SignupCodeBuckets(burst: 2, period: NoRefill);
        var page = Page(buckets, "10.0.0.9");

        Assert.Equal(EmailVerificationStatus.Success, await AskAsync(page, "a@y.example"));
        Assert.Equal(EmailVerificationStatus.Throttled, await AskAsync(page, "a@y.example"));
        Assert.Equal(EmailVerificationStatus.Invalid, await AskAsync(page, "name <b@y.example>"));
        Assert.Equal(EmailVerificationStatus.Success, await AskAsync(page, "b@y.example"));
    }

    [Fact]
    public async Task ThePage_KeepsItsAddress_WhenTheRequestIsGone()
    {
        using var buckets = new SignupCodeBuckets(burst: 1, period: NoRefill);
        var requests = new HttpContextAccessor { HttpContext = From("10.0.0.9") };
        var page = new CircuitSignupCodeLimit(requests, buckets, NullLogger<CircuitSignupCodeLimit>.Instance);
        requests.HttpContext = null;

        Assert.Null(page.Refusal(EmailVerificationPurpose.Signup));
        Assert.Equal(EmailVerificationStatus.TooManyFromNetwork, Page(buckets, "10.0.0.9").Refusal(EmailVerificationPurpose.Signup));
    }

    [Fact]
    public async Task ANewAddressOfAnAccount_CountsForTheNetwork_AndAResetDoesNot()
    {
        using var buckets = new SignupCodeBuckets(burst: 1, period: NoRefill);
        var page = Page(buckets, "10.0.0.9");

        Assert.Equal(EmailVerificationStatus.Success, await AskAsync(page, "x+1@y.example", EmailVerificationPurpose.VerifyEmail));
        Assert.Equal(EmailVerificationStatus.TooManyFromNetwork, await AskAsync(page, "x+2@y.example", EmailVerificationPurpose.VerifyEmail));
        Assert.Equal(EmailVerificationStatus.TooManyFromNetwork, await AskAsync(page, "a@y.example"));
        Assert.Equal(EmailVerificationStatus.Success, await AskAsync(page, "c@y.example", EmailVerificationPurpose.PasswordReset));
        Assert.Equal(["x+1@y.example", "c@y.example"], Sent());
    }

    [Fact]
    public async Task OverAll_AnotherNetworkWaitsToo_ButResetAndANewAddressStillSend()
    {
        using var buckets = new SignupCodeBuckets(burst: 1, period: NoRefill, total: 1, totalPeriod: NoRefill);
        Assert.Equal(EmailVerificationStatus.Success, await AskAsync(Page(buckets, "10.0.0.9"), "a@y.example"));

        var other = Page(buckets, "10.0.0.10");
        Assert.Equal(EmailVerificationStatus.TooManySignups, await AskAsync(other, "b@y.example"));
        Assert.Equal(EmailVerificationStatus.Success, await AskAsync(other, "c@y.example", EmailVerificationPurpose.PasswordReset));
        var third = Page(buckets, "10.0.0.11");
        Assert.Equal(EmailVerificationStatus.Success, await AskAsync(third, "d@y.example", EmailVerificationPurpose.VerifyEmail));
        Assert.Equal(["a@y.example", "c@y.example", "d@y.example"], Sent());
    }

    public void Dispose() => h.Dispose();

    private static string RepoRoot([CallerFilePath] string thisFile = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(thisFile)!, "..", "..", ".."));

    private static CircuitSignupCodeLimit Page(SignupCodeBuckets buckets, string address) =>
        new(new HttpContextAccessor { HttpContext = From(address) }, buckets, NullLogger<CircuitSignupCodeLimit>.Instance);

    private static DefaultHttpContext From(string address)
    {
        var http = new DefaultHttpContext();
        http.Connection.RemoteIpAddress = IPAddress.Parse(address);
        return http;
    }

    private async Task<EmailVerificationStatus> AskAsync(
        ISignupCodeLimit? limit,
        string email,
        EmailVerificationPurpose purpose = EmailVerificationPurpose.Signup)
    {
        var codes = new EmailVerificationService(h.DbContextFactory, hashes, mail, NullLogger<EmailVerificationService>.Instance, limit);
        return (await codes.IssueCodeAsync(purpose, email, null)).Status;
    }

    private List<string> Sent() => mail.ReceivedCalls()
        .Where(c => c.GetMethodInfo().Name == nameof(IEmailSender.SendAsync))
        .Select(c => (string)c.GetArguments()[0]!)
        .ToList();
}
