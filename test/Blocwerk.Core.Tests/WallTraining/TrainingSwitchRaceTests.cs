// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Services;
using Blocwerk.Core.WallTraining;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>An administrator's switch against whatever else writes the same account at that moment.</summary>
public sealed class TrainingSwitchRaceTests
{
    [PostgresFact]
    public async Task TwoAdministrators_SwitchingTheSameUser_TakeTurns()
    {
        using var pg = new WallTestHarness(PostgresTestDatabase.Create());
        using var s = await TrainingScenario.SeedAsync(pg);
        s.ActAs(s.Admin);
        Task? second = null;
        var waited = false;
        var saving = new BeforeSave(async () =>
        {
            second = Task.Run(() => s.Access().SetEnabledAsync(s.Stranger.Id, false));
            waited = await Task.WhenAny(second, Task.Delay(TimeSpan.FromSeconds(1))) != second;
        });

        await Access(pg, s, saving).SetEnabledAsync(s.Stranger.Id, true);
        await second!;

        Assert.True(waited);
        await using var db = pg.CreateContext();
        Assert.False(await TrainingGate.AnswerAsync(db, s.Stranger.Id, default));
    }

    /// <summary>The account is about to go away: the administrator is told, and finds the block missing on the other one.</summary>
    [PostgresFact]
    public async Task SwitchingOffTheLeavingAccount_DuringAMerge_WaitsAndSaysThatItIsGone()
    {
        using var pg = new WallTestHarness(PostgresTestDatabase.Create());
        using var s = await TrainingScenario.SeedAsync(pg);
        s.ActAs(s.Admin);
        Task? off = null;
        var waited = false;
        var merging = new BeforeSave(async () =>
        {
            off = Task.Run(() => s.Access().SetEnabledAsync(s.Trainer.Id, false));
            waited = await Task.WhenAny(off, Task.Delay(TimeSpan.FromSeconds(1))) != off;
        });
        var merges = new AccountMergeService(
            new InterceptedFactory(pg.DbContextFactory.ConnectionString, merging), NullLogger<AccountMergeService>.Instance);

        await merges.MergeUsersAsync(s.Trainer.Id, s.Stranger.Id);
        var told = await Assert.ThrowsAsync<TrainingRefusedException>(() => off!);

        Assert.True(waited);
        Assert.Equal(TrainingAccessService.NoSuchAccount, told.Message);
    }

    [PostgresFact]
    public async Task AMergeStartedWhileTheAccountIsSwitchedOff_WaitsAndKeepsItOff()
    {
        using var pg = new WallTestHarness(PostgresTestDatabase.Create());
        using var s = await TrainingScenario.SeedAsync(pg);
        s.ActAs(s.Admin);
        var merges = new AccountMergeService(pg.DbContextFactory, NullLogger<AccountMergeService>.Instance);
        Task? merge = null;
        var waited = false;
        var saving = new BeforeSave(async () =>
        {
            merge = Task.Run(() => merges.MergeUsersAsync(s.Trainer.Id, s.Stranger.Id));
            waited = await Task.WhenAny(merge, Task.Delay(TimeSpan.FromSeconds(1))) != merge;
        });

        await Access(pg, s, saving).SetEnabledAsync(s.Trainer.Id, false);
        await merge!;

        Assert.True(waited);
        await using var db = pg.CreateContext();
        Assert.False(await TrainingGate.AnswerAsync(db, s.Stranger.Id, default));
    }

    private static TrainingAccessService Access(WallTestHarness pg, TrainingScenario s, BeforeSave saving) =>
        new(new InterceptedFactory(pg.DbContextFactory.ConnectionString, saving), s.Gate(), new TrainingQuota(s.Settings));
}
