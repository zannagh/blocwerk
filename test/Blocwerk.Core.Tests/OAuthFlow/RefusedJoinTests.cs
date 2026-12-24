// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests.OAuthFlow;

/// <summary>Linking a login whose account has a password, with the real merge: where the browser goes, and what stays.</summary>
public sealed class RefusedJoinTests : IAsyncLifetime
{
    private OAuthFlowTestHost host = null!;
    private TestBrowser browser = null!;

    public async Task InitializeAsync()
    {
        host = await OAuthFlowTestHost.StartAsync();
        browser = host.NewBrowser();
        var merges = new AccountMergeService(host.Db, NullLogger<AccountMergeService>.Instance);
        host.Merges.MergeUsersAsync(Arg.Any<Guid>(), Arg.Any<Guid>())
            .Returns(call => merges.MergeUsersAsync(call.ArgAt<Guid>(0), call.ArgAt<Guid>(1)));
    }

    public async Task DisposeAsync()
    {
        browser.Dispose();
        await host.DisposeAsync();
    }

    /// <summary>A legacy owner is known only by the end of its identifier, without a row for the login.</summary>
    [Theory]
    [InlineData(false, true, "/profile?link=protected")]
    [InlineData(true, true, "/profile?link=protected")]
    [InlineData(false, false, "/profile?link=merged")]
    [InlineData(true, false, "/profile?link=merged")]
    public async Task AnAccountWithAPassword_IsNotJoined_AndTheProfileSaysSo(bool legacy, bool hasPassword, string target)
    {
        var me = await browser.SignInAsync(host, "github", "me");
        var other = new User { Identifier = "Second__second", PasswordHash = hasPassword ? "hash" : null };
        await using (var db = host.Db.CreateDbContext())
        {
            db.Users.Add(other);
            if (!legacy)
            {
                db.UserIdentities.Add(new UserIdentity { UserId = other.Id, Provider = "google", ProviderUserId = "second" });
            }

            await db.SaveChangesAsync();
        }

        var state = await browser.BeginLinkAsync("google");
        var code = host.Providers.Issue("google", "second");
        await browser.ReturnFromProviderAsync(state!, code);

        Assert.Equal(target, (await browser.CompleteAsync(state!, code)).Headers.Location!.ToString());

        await using var after = host.Db.CreateDbContext();
        Assert.Equal(hasPassword, await after.Users.AnyAsync(u => u.Id == other.Id));
        Assert.Equal(hasPassword ? (legacy ? null : other.Id.ToString()) : me, await host.OwnerOfAsync("google", "second"));
        Assert.Equal(me, await browser.WhoAmIAsync());
    }
}
