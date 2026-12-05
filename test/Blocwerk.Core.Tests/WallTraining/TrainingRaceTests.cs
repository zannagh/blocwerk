// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Data.Common;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.WallTraining;
using Blocwerk.Core.WallTraining.Bundles;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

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

    [PostgresFact]
    public async Task OnPostgres_AConfirmCommittingDuringAWithdrawal_MakesTheWithdrawalTryAgain()
    {
        using var pg = new WallTestHarness(PostgresTestDatabase.Create());
        using var s = await TrainingScenario.SeedAsync(pg);
        var id = await s.ReadyAsync();
        await s.Bundles().ConfirmAsync(id, await s.StampAsync(id));
        await s.Bundles().EditAgainAsync(id);
        var stamp = await s.StampAsync(id);
        var version = 0;

        // The withdrawal has read the project and its versions; the other tab's confirm commits before it saves.
        var paused = new BeforeSave(async () => version = await s.Bundles().ConfirmAsync(id, stamp));
        var withdrawing = new TrainingBundleService(
            new InterceptedFactory(pg.DbContextFactory.ConnectionString, paused), s.Gate(), s.Store, NullLogger<TrainingBundleService>.Instance);

        Assert.True(await withdrawing.WithdrawAsync(id));

        Assert.Equal(2, version);
        Assert.NotNull(paused.Failure);
        Assert.True(TrainingConflicts.IsConflict(paused.Failure));
        Assert.Equal(0, s.StoredFiles());
        await using var db = pg.CreateContext();
        Assert.Equal(2, await db.TrainingBundles.CountAsync(b => b.WithdrawnAt != null && b.File == string.Empty));
    }

    [PostgresFact]
    public async Task OnPostgres_AConfirmLosingToAWithdrawal_FailsWithAConflict_AndLeavesNoFile()
    {
        using var pg = new WallTestHarness(PostgresTestDatabase.Create());
        using var s = await TrainingScenario.SeedAsync(pg);
        var id = await s.ReadyAsync();
        var stamp = await s.StampAsync(id);

        // The confirm has built and stored its zip; the withdrawal commits before the confirm saves its rows.
        var paused = new BeforeSave(async () => await s.Bundles().WithdrawAsync(id));
        var confirming = new TrainingBundleService(
            new InterceptedFactory(pg.DbContextFactory.ConnectionString, paused), s.Gate(), s.Store, NullLogger<TrainingBundleService>.Instance);

        var lost = await Assert.ThrowsAnyAsync<Exception>(() => confirming.ConfirmAsync(id, stamp));

        Assert.True(TrainingConflicts.IsConflict(lost));
        Assert.Equal(0, s.StoredFiles());
        await using var db = pg.CreateContext();
        Assert.Empty(await db.TrainingBundles.ToListAsync());
        Assert.Equal(TrainingProjectState.Withdrawn, (await db.TrainingProjects.SingleAsync()).State);
    }

    [PostgresFact]
    public Task OnPostgres_ARenameLosingToAWithdrawal_WritesNothing() => RenameLosesToWithdrawalAsync(new WallTestHarness(PostgresTestDatabase.Create()));

    [Fact]
    public Task ARenameLosingToAWithdrawal_WritesNothing() => RenameLosesToWithdrawalAsync(new WallTestHarness());

    private static async Task RenameLosesToWithdrawalAsync(WallTestHarness harness)
    {
        using var _ = harness;
        using var s = await TrainingScenario.SeedAsync(harness);
        var id = await s.ReadyAsync();
        var paused = new BeforeSave(async () => await s.Bundles().WithdrawAsync(id));
        var renaming = new TrainingProjectService(
            new InterceptedFactory(harness.DbContextFactory.ConnectionString, paused), s.Gate(), new TrainingQuota(s.Settings),
            new TrainingImageIntake(s.Settings), s.Store, s.Slots, NullLogger<TrainingProjectService>.Instance);

        var refused = await Assert.ThrowsAsync<TrainingRefusedException>(() => renaming.RenameAsync(id, "my secret gym"));

        Assert.Equal(TrainingConflicts.Message, refused.Message);

        Assert.True(paused.Ran);
        await using var db = harness.CreateContext();
        var project = await db.TrainingProjects.SingleAsync();
        Assert.Equal((TrainingProjectState.Withdrawn, TrainingWithdrawal.Title), (project.State, project.Title));
    }

    [Fact]
    public async Task ARenameWhileTheDetectorRuns_DoesNotCostTheProposal()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await s.Projects().CreateAsync(DrawnPhoto.Jpeg());

        // Save 1 claims the photo, save 2 stores the proposal: the owner renames it right before that.
        var rename = new BeforeSave(async () => await s.Projects().RenameAsync(id, "renamed meanwhile"), onSave: 2);
        var detector = Substitute.For<IHoldDetectionService>();
        detector.DetectHoldsAsync(Arg.Any<byte[]>(), Arg.Any<HoldDetectionParameters?>()).Returns([new DetectedHold(0.3, 0.4, 0.05, null, 0.9)]);
        var services = new ServiceCollection().AddSingleton(detector).BuildServiceProvider();
        var runner = new TrainingDetectionRunner(
            new InterceptedRoot(h.DbContextFactory.ConnectionString, rename),
            s.Store,
            services.GetRequiredService<IServiceScopeFactory>(),
            s.Settings,
            NullLogger<TrainingDetectionRunner>.Instance);

        await runner.RunAsync(id, CancellationToken.None);

        Assert.True(rename.Ran);
        await using var db = h.CreateContext();
        var project = await db.TrainingProjects.SingleAsync(p => p.Id == id);
        Assert.Equal((TrainingDetectionState.Done, "renamed meanwhile"), (project.DetectionState, project.Title));
        Assert.Single(TrainingLabels.Parse(project.ProposalJson).Holds);
    }

    /// <summary>A background database factory over the harness's database with one interceptor in.</summary>
    private sealed class InterceptedRoot(string connectionString, IInterceptor interceptor)
        : RootDbContextFactory(new DbContextOptionsBuilder<BlocwerkDbContext>().Options)
    {
        public override BlocwerkDbContext CreateDbContext() => TestDb.Create(connectionString, interceptor);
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

    /// <summary>Runs something once, right before the given save (the first by default), and keeps what a failed save threw.</summary>
    private sealed class BeforeSave(Func<Task> act, int onSave = 1) : SaveChangesInterceptor
    {
        private int saves;

        public bool Ran { get; private set; }

        public Exception? Failure { get; private set; }

        public override Task SaveChangesFailedAsync(DbContextErrorEventData eventData, CancellationToken cancellationToken = default)
        {
            Failure ??= eventData.Exception;
            return Task.CompletedTask;
        }

        public override async ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default)
        {
            if (!Ran && ++saves == onSave)
            {
                Ran = true;
                await act();
            }

            return result;
        }
    }
}
