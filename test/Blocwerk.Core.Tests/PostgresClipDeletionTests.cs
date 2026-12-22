// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Microsoft.EntityFrameworkCore;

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
}
