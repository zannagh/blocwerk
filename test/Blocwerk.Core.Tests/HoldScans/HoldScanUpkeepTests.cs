// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.HoldScans;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.HoldScans;

/// <summary>Writes racing deletions, and what an account merge or erasure leaves for the upkeep.</summary>
public sealed class HoldScanUpkeepTests : IDisposable
{
    private readonly HoldScanTestBed bed = new();

    public void Dispose() => bed.Dispose();

    [Fact]
    public async Task AWriteAfterADeletion_MakesNoFolderAgain()
    {
        var owner = await bed.AddUserAsync("owner-of-scan");
        var scan = await bed.SeedAsync(owner.Id);
        bed.Harness.ActingUser = owner;
        await bed.Service().DeleteAsync(scan.Id);

        var written = await bed.Folders.PutAsync(scan.Folder!.Value, HoldScanFile.Scan, new MemoryStream([1]), default);

        Assert.False(written);
        Assert.False(bed.HasFolder(scan.Folder!.Value));
    }

    [Fact]
    public async Task ARowPutInWhileAnAccountWasErased_IsGivenUp_WithItsFiles()
    {
        var erased = await bed.AddUserAsync("erased");
        var late = await bed.SeedAsync(erased.Id);
        await using (var db = bed.Harness.CreateContext())
        {
            await db.Users.Where(u => u.Id == erased.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(u => u.DeletedAt, DateTimeOffset.UtcNow));
        }

        await bed.Remover.FinishAsync(null, default);

        Assert.Empty(await bed.RowsAsync());
        Assert.False(bed.HasFolder(late.Folder!.Value));
    }

    [Fact]
    public async Task ADeletionsRetry_LeavesARowThatWasSentAgain()
    {
        var owner = await bed.AddUserAsync("owner-of-scan");
        var scan = await bed.SeedAsync(owner.Id);
        bed.Harness.ActingUser = owner;
        var again = Guid.NewGuid();
        var remover = bed.RemoverOver(new HookedStore(bed.Store, async _ =>
        {
            await using var db = bed.Harness.CreateContext();
            await db.HoldScans.ExecuteUpdateAsync(
                s => s.SetProperty(x => x.Folder, again).SetProperty(x => x.Status, HoldScanStatus.Uploading));
        }));

        await new HoldScanService(bed.Harness.DbContextFactory, bed.Harness.CurrentUser, remover).DeleteAsync(scan.Id);

        Assert.Equal(again, Assert.Single(await bed.RowsAsync()).Folder);
    }

    [Fact]
    public async Task AStopRightAfterAMerge_LeavesTheDroppedFilesOnRecord_AndTheUpkeepFinishes()
    {
        var (source, target) = (await bed.AddUserAsync("source"), await bed.AddUserAsync("target"));
        var both = Guid.NewGuid();
        var lesser = await bed.SeedAsync(source.Id, both, HoldScanStatus.Uploading);
        var kept = await bed.SeedAsync(target.Id, both);
        var moved = await bed.SeedAsync(source.Id);

        // No remover: the server stopped between the commit and the files.
        await new AccountMergeService(bed.Harness.DbContextFactory, NullLogger<AccountMergeService>.Instance)
            .MergeUsersAsync(source.Id, target.Id);
        await bed.Remover.FinishAsync(null, default);
        await bed.Recovery.RunAsync(default);

        Assert.False(bed.HasFolder(lesser.Folder!.Value));
        Assert.True(bed.HasFolder(kept.Folder!.Value));
        Assert.Equal(target.Id, (await HoldScanRecords.ReadAsync(bed.Store, moved.Folder!.Value, default))!.UserId);
    }

    [Fact]
    public async Task OfTwoCompleteCopies_TheOneFinishedLaterStays()
    {
        var (source, target) = (await bed.AddUserAsync("source"), await bed.AddUserAsync("target"));
        var both = Guid.NewGuid();
        var newer = await bed.SeedAsync(source.Id, both);
        var older = await bed.SeedAsync(target.Id, both);
        await using (var db = bed.Harness.CreateContext())
        {
            await db.HoldScans.Where(s => s.UserId == source.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.CompletedAt, DateTimeOffset.UtcNow));
        }

        await new AccountMergeService(bed.Harness.DbContextFactory, NullLogger<AccountMergeService>.Instance, holdScans: bed.Remover)
            .MergeUsersAsync(source.Id, target.Id);

        var row = Assert.Single(await bed.RowsAsync(), s => s.Id == both);
        Assert.Equal(newer.Folder, row.Folder);
        Assert.False(bed.HasFolder(older.Folder!.Value));
    }

    [Fact]
    public async Task AFailureAfterTheCommit_IsNoFailedErasureOrMerge()
    {
        await bed.Harness.SeedWallAsync();
        var (source, target) = (await bed.AddUserAsync("source"), await bed.AddUserAsync("target"));
        var both = Guid.NewGuid();
        await bed.SeedAsync(source.Id, both);
        await bed.SeedAsync(target.Id, both);
        var failing = bed.RemoverOver(new HookedStore(bed.Store, _ => throw new InvalidOperationException("The store is gone.")));

        await new AccountMergeService(bed.Harness.DbContextFactory, NullLogger<AccountMergeService>.Instance, holdScans: failing)
            .MergeUsersAsync(source.Id, target.Id);
        bed.Harness.ActingUser = target;
        var service = new AccountDeletionService(
            bed.Harness.DbContextFactory,
            bed.Harness.BetaStorage,
            bed.Harness.CurrentUser,
            NullLogger<AccountDeletionService>.Instance,
            holdScans: failing);

        Assert.True(await service.DeleteAsync(target.Id));
    }
}
