// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Authentication.Services;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.SecondFactor;
using Blocwerk.Core.Services;
using Blocwerk.Core.WallUndo;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using NSubstitute;

namespace Blocwerk.Core.Tests.AccountChanges;

/// <summary>What a request about the second factor read before it got the account's row, and what was changed until then.</summary>
[Trait("Db", "Postgres")]
public sealed class PostgresSecondFactorRaceTests : IDisposable
{
    private readonly WallTestHarness h = new(PostgresTestDatabase.Create());

    /// <summary>Two-factor was off when the password was checked, so no authenticator's code was asked for.</summary>
    [PostgresFact]
    public async Task NewCodesWhileTwoFactorGoesOn_AreNotMadeWithThePasswordAlone()
    {
        var account = await TwoFactorAccount.AddAsync(h);
        await account.ChangeAsync(u => u.TotpEnabled = false);
        IReadOnlyList<string> owners = [];

        var making = await WhileHeldAsync(
            account,
            () => account.RecoveryCodes.MakeAsync(TwoFactorAccount.Password, null),
            async db =>
            {
                await db.Users.Where(u => u.Id == account.User.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.TotpEnabled, true));
                owners = await SecondFactorRows.ReplaceCodesAsync(db, account.User.Id);
            });

        await Assert.ThrowsAsync<UserFacingException>(() => making);
        Assert.Equal(10, await account.CodesLeftAsync());
        Assert.Equal(TotpCheckOutcome.Passed, await account.SignInAsync(owners[0]));
    }

    [PostgresFact]
    public async Task SwitchingOffWhileThePasswordChanges_NeedsTheNewOne()
    {
        var account = await TwoFactorAccount.AddAsync(h);
        var codes = await account.AddCodesAsync();
        var hash = new PasswordService().Hash("another-horse-2");

        var switching = await WhileHeldAsync(
            account,
            () => account.Page().DisableTotpAsync(codes[0], TwoFactorAccount.Password),
            db => db.Users.Where(u => u.Id == account.User.Id).ExecuteUpdateAsync(s => s.SetProperty(u => u.PasswordHash, hash)));

        Assert.False(await switching);
        Assert.True((await account.ReloadAsync()).TotpEnabled);
        Assert.Equal(10, await account.CodesLeftAsync());
    }

    /// <summary>
    /// Both take the account's row first. The other way round they block each other, and Postgres ends either of them. The
    /// deletion is still refused, because the code went after it began, but with nothing erased, and the next try works.
    /// </summary>
    [PostgresFact]
    public async Task ACodeUsedWhileTheAccountIsDeleted_IsNoDeadlock()
    {
        var account = await TwoFactorAccount.AddAsync(h);
        var codes = await account.AddCodesAsync();
        var deletion = DeletionFixture.CreateService(h, Substitute.For<IBetaVideoStorage>());
        var used = false;

        var deleting = await WhileHeldAsync(
            account,
            () => deletion.DeleteAsync(account.User.Id),
            async db => used = await SecondFactorRows.UseCodeAsync(db, account.User.Id, RecoveryCodeFormat.Read(codes[0])!));

        Assert.True(used);
        var refusal = await Assert.ThrowsAnyAsync<Exception>(() => deleting);
        Assert.Equal(PostgresErrorCodes.SerializationFailure, Assert.IsType<PostgresException>(refusal.GetBaseException()).SqlState);
        Assert.Equal(9, await account.CodesLeftAsync());
        Assert.True(await deletion.DeleteAsync(account.User.Id));
        Assert.Equal(0, await account.CodesLeftAsync());
    }

    /// <summary>
    /// The deletion holds the account's row and waits for the wall; whoever holds the wall writes a row that names the
    /// account. If that had to wait too, Postgres would end one of them.
    /// </summary>
    [PostgresFact]
    public async Task ARowNamingTheAccountWhileItIsDeleted_IsNoDeadlock()
    {
        await h.SeedWallAsync();
        var successor = new User { Identifier = "successor" };
        await using (var db = h.CreateContext())
        {
            db.WallMembers.Add(new WallMember { WallId = h.WallId, User = successor, Role = WallRole.Admin });
            await db.SaveChangesAsync();
        }

        h.ActingUser = h.Owner;
        await using var changing = h.CreateContext();
        await using var change = await changing.Database.BeginTransactionAsync();
        await WallVersionLock.TakeAsync(changing, h.WallId, default);
        var deleting = Task.Run(() => DeletionFixture.CreateService(h, Substitute.For<IBetaVideoStorage>()).DeleteAsync(h.Owner.Id));
        await RowWaits.UntilOneOrDoneAsync(h, deleting);
        Assert.False(deleting.IsCompleted);

        changing.ApiKeys.Add(new ApiKey
        {
            Name = "sensor", Scope = ApiKeyScope.Wall, UserId = h.Owner.Id, WallId = h.WallId, KeyHash = "sha256-late", Prefix = "bwk_ddd",
        });
        await changing.SaveChangesAsync();
        await change.CommitAsync();

        Assert.True(await deleting);
        await using var after = h.CreateContext();
        Assert.Equal(successor.Id, (await after.Walls.IgnoreQueryFilters().SingleAsync(w => w.Id == h.WallId)).OwnerId);
    }

    public void Dispose() => h.Dispose();

    // Holds the account's row, starts the request, changes the account once the request waits (or has ended), and lets go.
    private async Task<Task<T>> WhileHeldAsync<T>(TwoFactorAccount account, Func<Task<T>> request, Func<BlocwerkDbContext, Task> change)
    {
        await using var db = h.CreateContext();
        await using var holding = await db.Database.BeginTransactionAsync();
        await SecondFactorRows.LockAsync(db, account.User.Id);
        var running = Task.Run(request);
        await RowWaits.UntilOneOrDoneAsync(h, running);
        await change(db);
        await holding.CommitAsync();
        await Task.WhenAny(running);
        return running;
    }
}
