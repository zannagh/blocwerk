// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Data.Common;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Blocwerk.Core.WallTraining;
using Blocwerk.Core.WallTraining.Bundles;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>Two things happening at once: an upload during an account deletion, two administrators on one switch.</summary>
public sealed class TrainingRaceTests : IDisposable
{
    private readonly WallTestHarness h = new();

    public void Dispose() => h.Dispose();

    [Fact]
    public async Task APhotoUploadedJustBeforeTheDeletion_LeavesNoFile()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var late = new BeforeTransaction(() => s.Projects().CreateAsync(DrawnPhoto.Jpeg(7)));
        var deletion = new AccountDeletionService(
            new InterceptedFactory(h.DbContextFactory.ConnectionString, late),
            h.BetaStorage,
            h.CurrentUser,
            NullLogger<AccountDeletionService>.Instance,
            trainingFiles: s.Store);

        Assert.True(await deletion.DeleteAsync(s.Trainer.Id));

        Assert.True(late.Ran);
        await using var db = h.CreateContext();
        Assert.Empty(await db.TrainingProjects.ToListAsync());
        Assert.Equal(0, s.StoredFiles());
    }

    [Fact]
    public async Task TwoAdministrators_SwitchingOnTheSameUser_BothSucceed()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        s.ActAs(s.Admin);
        var other = new BeforeSave(async () =>
        {
            await using var db = h.CreateContext();
            db.TrainingAccesses.Add(new TrainingAccess { UserId = s.Stranger.Id, EnabledByUserId = s.Admin.Id, EnabledAt = DateTimeOffset.UtcNow });
            await db.SaveChangesAsync();
        });
        var access = new TrainingAccessService(new InterceptedFactory(h.DbContextFactory.ConnectionString, other), s.Gate());

        await access.SetEnabledAsync(s.Stranger.Id, true);

        Assert.True(other.Ran);
        await using var check = h.CreateContext();
        Assert.Equal(1, await check.TrainingAccesses.CountAsync(a => a.UserId == s.Stranger.Id));
    }

    [Fact]
    public async Task AConfirmFromAnotherTabDuringAWithdrawal_LeavesNoFile()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await s.ReadyAsync();
        await s.Bundles().ConfirmAsync(id, await s.StampAsync(id));
        await s.Bundles().EditAgainAsync(id);
        var stamp = await s.StampAsync(id);
        var other = new BeforeSave(async () =>
        {
            try
            {
                await s.Bundles().ConfirmAsync(id, stamp);
            }
            catch (Exception)
            {
                // Refused by the withdrawal's transaction: fine, nothing of it may stay.
            }
        });
        var withdrawing = new TrainingBundleService(
            new InterceptedFactory(h.DbContextFactory.ConnectionString, other), s.Gate(), s.Store, NullLogger<TrainingBundleService>.Instance);

        Assert.True(await withdrawing.WithdrawAsync(id));

        Assert.True(other.Ran);
        Assert.Equal(0, s.StoredFiles());
        await using var db = h.CreateContext();
        Assert.All(await db.TrainingBundles.ToListAsync(), b => Assert.True(b.WithdrawnAt is not null && b.File.Length == 0));
    }

    [Fact]
    public async Task AFirstConfirmFromAnotherTabDuringADelete_LeavesNoFile()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await s.ReadyAsync();
        var stamp = await s.StampAsync(id);
        var other = new BeforeSave(async () =>
        {
            try
            {
                await s.Bundles().ConfirmAsync(id, stamp);
            }
            catch (Exception)
            {
                // Refused by the delete's transaction.
            }
        });
        var projects = new TrainingProjectService(
            new InterceptedFactory(h.DbContextFactory.ConnectionString, other), s.Gate(), new TrainingQuota(s.Settings),
            new TrainingImageIntake(s.Settings), s.Store, s.Slots, NullLogger<TrainingProjectService>.Instance);

        Assert.True(await projects.DeleteAsync(id));

        Assert.True(other.Ran);
        Assert.Equal(0, s.StoredFiles());
    }

    /// <summary>Contexts over the harness's database with one interceptor in.</summary>
    private sealed class InterceptedFactory(string connectionString, IInterceptor interceptor) : IDbContextFactory<BlocwerkDbContext>
    {
        public BlocwerkDbContext CreateDbContext() => TestDb.Create(connectionString, interceptor);
    }

    /// <summary>Runs something once, right before the first transaction begins.</summary>
    private sealed class BeforeTransaction(Func<Task> act) : DbTransactionInterceptor
    {
        public bool Ran { get; private set; }

        public override async ValueTask<InterceptionResult<DbTransaction>> TransactionStartingAsync(
            DbConnection connection, TransactionStartingEventData eventData, InterceptionResult<DbTransaction> result, CancellationToken cancellationToken = default)
        {
            if (!Ran)
            {
                Ran = true;
                await act();
            }

            return result;
        }
    }

    /// <summary>Runs something once, right before the first save.</summary>
    private sealed class BeforeSave(Func<Task> act) : SaveChangesInterceptor
    {
        public bool Ran { get; private set; }

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (!Ran)
            {
                Ran = true;
                await act();
            }

            return result;
        }
    }
}
