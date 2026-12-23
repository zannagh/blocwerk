// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.AccountChanges;

/// <summary>On a real database: how often a code is mailed to one address, asked several times at the same moment.</summary>
[Trait("Db", "Postgres")]
public sealed class PostgresMailedCodeLimitTests
{
    private const string Address = "anna@browser.test";

    private readonly IEmailSender mail = Substitute.For<IEmailSender>();
    private readonly IPasswordService hashes = Substitute.For<IPasswordService>();

    public PostgresMailedCodeLimitTests()
    {
        mail.IsConfigured.Returns(true);
        hashes.Hash(Arg.Any<string>()).Returns("hash");
        hashes.Verify(Arg.Any<string>(), Arg.Any<string>()).Returns(true);
    }

    [PostgresFact]
    public async Task AskedForSeveralTimesAtOnce_OneCodeIsMailed()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());

        var answers = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() => AskAsync(h))));

        Assert.Single(answers, a => a == EmailVerificationStatus.Success);
        Assert.Equal(7, answers.Count(a => a == EmailVerificationStatus.Throttled));
        Assert.Single(mail.ReceivedCalls(), c => c.GetMethodInfo().Name == nameof(IEmailSender.SendAsync));
        await using var db = h.CreateContext();
        Assert.Null((await db.EmailVerificationCodes.SingleAsync()).ConsumedUtc);
    }

    /// <summary>A mail server that takes its time must not keep the others waiting, each with a connection to the database.</summary>
    [PostgresFact]
    public async Task WhileAMailIsOnItsWay_AnotherAskIsAnsweredAtOnce()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        var (sending, sent) = HoldTheMail();

        var first = Task.Run(() => AskAsync(h));
        await sending.Task.WaitAsync(TimeSpan.FromSeconds(30));
        var second = await Task.Run(() => AskAsync(h)).WaitAsync(TimeSpan.FromSeconds(30));
        sent.SetResult();

        Assert.Equal(EmailVerificationStatus.Throttled, second);
        Assert.Equal(EmailVerificationStatus.Success, await first);
    }

    /// <summary>Otherwise the code somebody already has is refused meanwhile, and tries on the new one leave no count when its mail fails.</summary>
    [PostgresFact]
    public async Task WhileAMailIsOnItsWay_TheEarlierCodeIsTheOneThatCounts()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        hashes.Hash(Arg.Any<string>()).Returns("earlier", "new");
        hashes.Verify(Arg.Any<string>(), Arg.Any<string>()).Returns(call => call.ArgAt<string>(0) == "earlier" && call.ArgAt<string>(1) == "111111");
        Assert.Equal(EmailVerificationStatus.Success, await AskAsync(h));
        await using (var db = h.CreateContext())
        {
            await db.EmailVerificationCodes.ExecuteUpdateAsync(s => s.SetProperty(c => c.CreatedUtc, DateTimeOffset.UtcNow.AddMinutes(-2)));
        }

        var (sending, sent) = HoldTheMail();
        var second = Task.Run(() => AskAsync(h));
        await sending.Task.WaitAsync(TimeSpan.FromSeconds(30));

        Assert.Equal(EmailVerificationStatus.Invalid, await TryAsync(h, "222222"));
        Assert.Equal(EmailVerificationStatus.Success, await TryAsync(h, "111111"));
        sent.SetException(new InvalidOperationException("mail server down"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => second);

        await using var after = h.CreateContext();
        Assert.Equal(1, (await after.EmailVerificationCodes.SingleAsync()).AttemptCount);
    }

    [PostgresFact]
    public async Task ACodeWhoseMailIsOut_CanBeUsed()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        Assert.Equal(EmailVerificationStatus.Success, await AskAsync(h));

        Assert.Equal(EmailVerificationStatus.Success, await TryAsync(h, "111111"));
    }

    [PostgresFact]
    public async Task AMailThatFails_TakesNoPlace_AndLeavesTheEarlierCodeWorking()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        Assert.Equal(EmailVerificationStatus.Success, await AskAsync(h));
        await using (var db = h.CreateContext())
        {
            await db.EmailVerificationCodes.ExecuteUpdateAsync(s => s.SetProperty(c => c.CreatedUtc, DateTimeOffset.UtcNow.AddMinutes(-2)));
        }

        mail.SendAsync(default!, default!, default!, default!, default).ReturnsForAnyArgs(Task.FromException(new InvalidOperationException("mail server down")));
        await Assert.ThrowsAsync<InvalidOperationException>(() => AskAsync(h));

        await using (var db = h.CreateContext())
        {
            Assert.Null((await db.EmailVerificationCodes.SingleAsync()).ConsumedUtc);
        }

        mail.SendAsync(default!, default!, default!, default!, default).ReturnsForAnyArgs(Task.CompletedTask);
        Assert.Equal(EmailVerificationStatus.Success, await AskAsync(h));
        await using var after = h.CreateContext();
        Assert.Equal([false, true], await after.EmailVerificationCodes.OrderBy(c => c.CreatedUtc).Select(c => c.ConsumedUtc == null).ToListAsync());
    }

    // Sending completes once a mail is really on its way: a When/Do would already run while the answer is set up here.
    private (TaskCompletionSource Sending, TaskCompletionSource Sent) HoldTheMail()
    {
        var sending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var sent = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        mail.SendAsync(default!, default!, default!, default!, default).ReturnsForAnyArgs(_ =>
        {
            sending.TrySetResult();
            return sent.Task;
        });
        return (sending, sent);
    }

    private async Task<EmailVerificationStatus> AskAsync(WallTestHarness h) =>
        (await Codes(h).IssueCodeAsync(EmailVerificationPurpose.VerifyEmail, Address, null)).Status;

    private async Task<EmailVerificationStatus> TryAsync(WallTestHarness h, string code) =>
        (await Codes(h).VerifyCodeAsync(EmailVerificationPurpose.VerifyEmail, Address, code)).Status;

    private EmailVerificationService Codes(WallTestHarness h) =>
        new(h.DbContextFactory, hashes, mail, NullLogger<EmailVerificationService>.Instance);
}
