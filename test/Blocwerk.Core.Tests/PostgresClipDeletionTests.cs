// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests;

/// <summary>On a real database: a deletion that waits for the worker's swap deletes the file the swap brought, not the one before it.</summary>
[Trait("Db", "Postgres")]
public sealed class PostgresClipDeletionTests
{
    [PostgresTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AFileSwappedInWhileTheDeletionWaits_GoesToo(bool byLeaving)
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        var clip = await BetaVideoDeletionTests.ConvertedAsync(h);
        var old = (await OldClips.RowAsync(h, clip)).StoragePath!;
        var temp = h.BetaStorage.CreateTempPath(".mp4");
        await File.WriteAllBytesAsync(temp, FakeTranscoder.Copied);
        var swapped = h.BetaStorage.Commit(temp, ".mp4");

        await using var worker = h.CreateContext();
        await using var swap = await worker.Database.BeginTransactionAsync();
        await worker.BetaVideos.Where(v => v.Id == clip).ExecuteUpdateAsync(s => s.SetProperty(v => v.StoragePath, swapped));
        var deletion = PostgresMembershipTests.Capture(byLeaving
            ? BetaVideoDeletionTests.Membership(h).LeaveAsync(h.WallId, deleteBetaVideos: true)
            : h.BetaVideoService.DeleteVideoAsync(clip));
        await using (var watcher = h.CreateContext())
        {
            await PostgresMembershipTests.WaitForLockWaitersAsync(watcher, 1, deletion);
        }

        await swap.CommitAsync();
        h.BetaStorage.Delete(old); // As the worker does after its write.

        Assert.Null(await deletion);
        BetaVideoDeletionTests.AssertStoreIsEmpty(h);
    }

    [PostgresTheory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AFileSwappedInWhileItsBoulderIsDeleted_GoesToo(bool wholeWall)
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        var boulder = await OldClips.BoulderAsync(h);
        var clip = await ClipsOfDeletedBouldersTests.StoreClipAsync(h, boulder);
        var temp = h.BetaStorage.CreateTempPath(".mp4");
        await File.WriteAllBytesAsync(temp, FakeTranscoder.Copied);
        var swapped = h.BetaStorage.Commit(temp, ".mp4");

        await using var worker = h.CreateContext();
        await using var swap = await worker.Database.BeginTransactionAsync();
        await worker.BetaVideos.Where(v => v.Id == clip.ClipId).ExecuteUpdateAsync(s => s.SetProperty(v => v.StoragePath, swapped));
        var deletion = PostgresMembershipTests.Capture(
            wholeWall ? h.WallService.DeleteWallAsync(h.WallId) : h.BoulderService.DeleteBoulderAsync(boulder));
        await using (var watcher = h.CreateContext())
        {
            await PostgresMembershipTests.WaitForLockWaitersAsync(watcher, 1, deletion);
        }

        await swap.CommitAsync();
        h.BetaStorage.Delete(clip.File);

        Assert.Null(await deletion);
        BetaVideoDeletionTests.AssertStoreIsEmpty(h);
    }

    /// <summary>The upload checked the boulder before; its row would go with the boulder, and nobody would know its file.</summary>
    [PostgresFact]
    public async Task AnUploadThatEndsWhileItsBoulderIsDeleted_TakesItsFileBack()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        var boulder = await OldClips.BoulderAsync(h);
        await using var db = h.CreateContext();
        await using var transaction = await db.Database.BeginTransactionAsync();
        Assert.Empty(await ClipsOfDeletedBoulders.DeleteRowsAsync(db, db.Boulders.Where(b => b.Id == boulder), NullLogger.Instance, default));

        var upload = PostgresMembershipTests.Capture(h.BetaVideoService.AddVideoAsync(boulder, OldClips.Bytes, "video/mp4", null, "new.mp4"));
        await using (var watcher = h.CreateContext())
        {
            await PostgresMembershipTests.WaitForLockWaitersAsync(watcher, 1, upload);
        }

        await db.Boulders.Where(b => b.Id == boulder).ExecuteDeleteAsync();
        await transaction.CommitAsync();

        Assert.NotNull(await upload);
        BetaVideoDeletionTests.AssertStoreIsEmpty(h);
    }
}
