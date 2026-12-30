// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>Deleting and merging accounts, and that a training project touches no wall.</summary>
public sealed class TrainingAccountTests : IDisposable
{
    private readonly WallTestHarness h = new();

    public void Dispose() => h.Dispose();

    [Fact]
    public async Task DeletingTheAccount_RemovesRowsAndFiles()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        await s.Projects().CreateAsync(DrawnPhoto.Jpeg());
        var deletion = new AccountDeletionService(
            h.DbContextFactory, h.BetaStorage, h.CurrentUser, NullLogger<AccountDeletionService>.Instance, trainingFiles: s.Store);

        Assert.Equal(1, (await deletion.PreviewAsync(s.Trainer.Id)).TrainingPhotosRemoved);
        Assert.True(await deletion.DeleteAsync(s.Trainer.Id));

        await using var db = h.CreateContext();
        Assert.Empty(await db.TrainingProjects.ToListAsync());
        Assert.Empty(await db.TrainingAccesses.ToListAsync());
        Assert.Equal(0, s.StoredFiles());
    }

    /// <summary>What the privacy page says: a withdrawn photo leaves its hashes, a deleted account only a downloaded photo's split.</summary>
    [Fact]
    public async Task DeletingTheAccount_AlsoRemovesWhatWithdrawingKept_ButTheSplitOfADownloadedPhoto()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await s.ReadyAsync();
        await s.Bundles().ConfirmAsync(id, await s.StampAsync(id));
        await using var db = h.CreateContext();
        db.TrainingSplits.Add(new TrainingSplit { ProjectId = id, Split = "train", AssignedAt = DateTimeOffset.UtcNow });
        await db.SaveChangesAsync();
        await s.Bundles().WithdrawAsync(id);
        Assert.NotEmpty((await db.TrainingProjects.AsNoTracking().SingleAsync()).ImageHash);
        var deletion = new AccountDeletionService(
            h.DbContextFactory, h.BetaStorage, h.CurrentUser, NullLogger<AccountDeletionService>.Instance, trainingFiles: s.Store);

        Assert.True(await deletion.DeleteAsync(s.Trainer.Id));

        Assert.Empty(await db.TrainingProjects.AsNoTracking().ToListAsync());
        Assert.Empty(await db.TrainingBundles.AsNoTracking().ToListAsync());
        Assert.Equal(id, (await db.TrainingSplits.AsNoTracking().SingleAsync()).ProjectId);
    }

    [Fact]
    public async Task MergingAccounts_MovesTheProjects_NotTheSwitch()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var id = await s.Projects().CreateAsync(DrawnPhoto.Jpeg());
        var merge = new AccountMergeService(h.DbContextFactory, NullLogger<AccountMergeService>.Instance);

        await merge.MergeUsersAsync(s.Trainer.Id, s.Stranger.Id);

        await using var db = h.CreateContext();
        Assert.Equal(s.Stranger.Id, (await db.TrainingProjects.SingleAsync(p => p.Id == id)).OwnerUserId);
        Assert.Empty(await db.TrainingAccesses.ToListAsync());
    }

    [Fact]
    public async Task AProject_LeavesNoTraceOnAnyWall()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var before = await CountsAsync();

        var id = await s.Projects().CreateAsync(DrawnPhoto.Jpeg());
        await s.Projects().RenameAsync(id, "renamed");
        await s.Projects().DeleteAsync(id);

        Assert.Equal(before, await CountsAsync());
    }

    private async Task<(int, int, int, int, int, int)> CountsAsync()
    {
        await using var db = h.CreateContext();
        return (
            await db.Walls.CountAsync(),
            await db.Holds.CountAsync(),
            await db.ActivityLog.CountAsync(),
            await db.WallChanges.CountAsync(),
            await db.ChangeJournalEntries.CountAsync(),
            await db.GpuJobs.CountAsync());
    }
}
