// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using Blocwerk.Authentication.Apple;
using Blocwerk.Core.AppleSignIn;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.AppleWeb;

/// <summary>A kept token whose link is gone is withdrawn at Apple, once, whatever removed the link.</summary>
public sealed class AppleGrantWithdrawalTests : IDisposable
{
    private const string Sub = "001.kept.sub";
    private const string Token = "refresh-secret";

    private readonly AppleWebHarness harness = new();

    [Theory]
    [InlineData("unlinked")]
    [InlineData("credentials reset")]
    [InlineData("refused by the owner")]
    [InlineData("account row gone")]
    [InlineData("merged into an account with its own")]
    public async Task HoweverTheLinkEnds_ItsTokenIsWithdrawnOnce(string how)
    {
        var user = await LinkedAsync(linkedOnWeb: how != "refused by the owner");
        await EndAsync(how, user);

        await PassesAsync(4);

        Assert.Equal([(Token, AppleWebTestKeys.ServicesId)], harness.Withdrawn);
        Assert.Empty(await GrantsAsync());
    }

    [Fact]
    public async Task WhileTheLinkIsThere_NothingIsWithdrawn_AlsoAfterAMergeThatMovedIt()
    {
        var user = await LinkedAsync();
        await PassesAsync(3);
        await MergeAsync(user, await harness.AddUserAsync("Bea"));
        await PassesAsync(3);

        Assert.Empty(harness.Withdrawn);
        Assert.Null(Assert.Single(await GrantsAsync()).OrphanedAt);
    }

    /// <summary>The job runs between the token and its link: it waits, and forgets about it once the link is there.</summary>
    [Fact]
    public async Task ATokenWhoseLinkIsJustBeingMade_IsNotTakenForALeftOne()
    {
        var user = await LinkedAsync();
        var link = await RemoveLinkAsync();
        await harness.Withdrawal.RunAsync();
        Assert.NotNull(Assert.Single(await GrantsAsync()).OrphanedAt);
        harness.Clock.Advance(AppleGrantWithdrawal.Grace - TimeSpan.FromSeconds(1));
        await harness.Withdrawal.RunAsync();
        Assert.Empty(harness.Withdrawn);

        await using (var db = harness.Db.CreateDbContext())
        {
            db.AppleLinks.Add(new AppleLink { Id = link.Id, UserId = user.Id, Subject = Sub, LinkedAt = link.LinkedAt, LinkedOnWeb = true });
            await db.SaveChangesAsync();
        }

        await PassesAsync(3);

        Assert.Empty(harness.Withdrawn);
        Assert.Null(Assert.Single(await GrantsAsync()).OrphanedAt);
    }

    [Fact]
    public async Task AnAppleIdLinkedAgain_KeepsItsSignIn_AndTheOldTokenGoes()
    {
        await LinkedAsync();
        await RemoveLinkAsync();
        var other = await harness.AddUserAsync("Bea");
        await harness.Links.LinkSubjectAsync(other.Id, Sub);

        await PassesAsync(3);

        Assert.Empty(harness.Withdrawn);
        Assert.Empty(await GrantsAsync());
    }

    [Theory]
    [InlineData(null)]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task WhenAppleIsAwayOrRefuses_ItIsTriedAgainLater_AndNoTokenIsLogged(HttpStatusCode? answer)
    {
        await LinkedAsync();
        await RemoveLinkAsync();
        harness.RevokeAnswer = answer;
        await PassesAsync(2);
        Assert.Single(harness.Withdrawn);
        await harness.Withdrawal.RunAsync();
        Assert.Single(harness.Withdrawn);
        Assert.Equal(1, Assert.Single(await GrantsAsync()).Attempts);

        harness.RevokeAnswer = HttpStatusCode.OK;
        harness.Clock.Advance(TimeSpan.FromMinutes(11));
        Assert.Equal(1, await harness.Withdrawal.RunAsync());

        Assert.Empty(await GrantsAsync());
        Assert.NotEmpty(harness.Log.Lines);
        Assert.All(harness.Log.Lines, l => Assert.DoesNotContain(Token, l.Text, StringComparison.Ordinal));
        Assert.All(harness.Log.Lines, l => Assert.DoesNotContain(Sub, l.Text, StringComparison.Ordinal));
    }

    [Fact]
    public async Task After30DaysWithoutApple_TheTokenGoes_AndTheLogSaysSo()
    {
        await LinkedAsync();
        await RemoveLinkAsync();
        harness.RevokeAnswer = null;
        await harness.Withdrawal.RunAsync();
        harness.Clock.Advance(AppleGrantWithdrawal.GiveUpAfter - TimeSpan.FromMinutes(1));
        await harness.Withdrawal.RunAsync();
        Assert.Single(await GrantsAsync());

        harness.Clock.Advance(TimeSpan.FromMinutes(1));
        await harness.Withdrawal.RunAsync();

        Assert.Empty(await GrantsAsync());
        Assert.Single(harness.Log.Lines, l => l.Level == LogLevel.Warning && l.Text.Contains("within 30 days", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ATokenThatCanNoLongerBeRead_Goes()
    {
        await LinkedAsync();
        await RemoveLinkAsync();
        await using (var db = harness.Db.CreateDbContext())
        {
            await db.AppleGrants.ExecuteUpdateAsync(s => s.SetProperty(g => g.Protected, "from a lost key ring"));
        }

        await PassesAsync(2);

        Assert.Empty(harness.Withdrawn);
        Assert.Empty(await GrantsAsync());
    }

    /// <summary>An installation without an Apple key: nothing is asked of Apple, kept or logged.</summary>
    [Fact]
    public async Task WithoutAnAppleKey_NothingIsKept_AndTheJobIsSilent()
    {
        using var bare = new AppleWebHarness(withKey: false);
        bare.NextRefreshToken = Token;
        await bare.Accounts.FindOrCreateAsync(Sub, "Ada");
        Assert.Null((await bare.RoundTripAsync(Sub)).Subject);

        Assert.Equal(0, await bare.Withdrawal.RunAsync());

        await using var db = bare.Db.CreateDbContext();
        Assert.Empty(await db.AppleGrants.ToListAsync());
        Assert.Empty(bare.Log.Lines);
    }

    /// <summary>The whole deletion: Apple is not asked during it, and what it leaves names nobody.</summary>
    [Fact]
    public async Task ADeletedAccount_LeavesOnlyTheTokenToBeWithdrawn()
    {
        using var world = new WallTestHarness();
        var fixture = await DeletionFixture.CreateAsync(world);
        var link = new AppleLink { UserId = fixture.LeaverId, Subject = Sub, LinkedAt = DateTimeOffset.UtcNow };
        await using (var db = world.CreateContext())
        {
            db.AppleLinks.Add(link);
            db.AppleGrants.Add(new AppleGrant { LinkId = link.Id, ClientId = "app.example.web", Protected = "ciphertext" });
            await db.SaveChangesAsync();
        }

        Assert.True(await fixture.Service.DeleteAsync(fixture.LeaverId));

        await using var check = world.CreateContext();
        Assert.Empty(await check.AppleLinks.ToListAsync());
        var left = await check.AppleGrants.SingleAsync();
        Assert.Equal((link.Id, "ciphertext"), (left.LinkId, left.Protected));
    }

    public void Dispose() => harness.Dispose();

    private async Task<User> LinkedAsync(bool linkedOnWeb = true)
    {
        var user = await harness.AddUserAsync("Ada");
        await using (var db = harness.Db.CreateDbContext())
        {
            db.AppleLinks.Add(new AppleLink { UserId = user.Id, Subject = Sub, LinkedAt = harness.Clock.GetUtcNow(), LinkedOnWeb = linkedOnWeb });
            await db.SaveChangesAsync();
        }

        await harness.Kept.KeepAsync(Sub, AppleWebTestKeys.ServicesId, Token);
        Assert.Single(await GrantsAsync());
        return user;
    }

    private async Task EndAsync(string how, User user)
    {
        await using var db = harness.Db.CreateDbContext();
        switch (how)
        {
            case "unlinked":
                Assert.True(await harness.Links.UnlinkAsync(user.Id));
                break;
            case "credentials reset":
                await AppleLinkReset.StageAsync(db, user.Id);
                await db.SaveChangesAsync();
                break;
            case "refused by the owner":
                Assert.True(await harness.Trust.RemoveUnconfirmedAsync(user.Id, Sub));
                break;
            case "account row gone":
                db.Users.Remove(await db.Users.SingleAsync(u => u.Id == user.Id));
                await db.SaveChangesAsync();
                break;
            default:
                var target = await harness.AddUserAsync("Bea");
                await harness.Links.LinkSubjectAsync(target.Id, "001.own");
                await MergeAsync(user, target);
                break;
        }
    }

    private async Task MergeAsync(User source, User target)
    {
        await using (var db = harness.Db.CreateDbContext())
        {
            // An account with a password of its own is never merged away.
            await db.Users.Where(u => u.Id == source.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.PasswordHash, (string?)null));
        }

        await new AccountMergeService(harness.Db, NullLogger<AccountMergeService>.Instance).MergeUsersAsync(source.Id, target.Id);
    }

    private async Task<AppleLink> RemoveLinkAsync()
    {
        await using var db = harness.Db.CreateDbContext();
        var link = await db.AppleLinks.SingleAsync();
        db.AppleLinks.Remove(link);
        await db.SaveChangesAsync();
        return link;
    }

    private async Task PassesAsync(int count)
    {
        for (var i = 0; i < count; i++)
        {
            await harness.Withdrawal.RunAsync();
            if (i < count - 1)
            {
                harness.Clock.Advance(AppleGrantWorker.Interval);
            }
        }
    }

    private async Task<List<AppleGrant>> GrantsAsync()
    {
        await using var db = harness.Db.CreateDbContext();
        return await db.AppleGrants.AsNoTracking().ToListAsync();
    }
}
