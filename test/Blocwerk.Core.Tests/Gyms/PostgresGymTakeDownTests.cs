// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>On a real database: a take-down that waits for the worker's swap deletes the file the swap brought, not the one before it.</summary>
[Trait("Db", "Postgres")]
public sealed class PostgresGymTakeDownTests
{
    [PostgresFact]
    public async Task AFileSwappedInWhileTheTakeDownWaits_GoesToo()
    {
        using var h = new WallTestHarness(PostgresTestDatabase.Create());
        var (w, userId, clips) = await GymTakeDownFilesTests.BarredWithClipsAsync(h, clips: 1);
        var clip = Assert.Single(clips);
        var old = (await OldClips.RowAsync(h, clip)).StoragePath!;
        var temp = h.BetaStorage.CreateTempPath(".mp4");
        await File.WriteAllBytesAsync(temp, FakeTranscoder.Copied);
        var swapped = h.BetaStorage.Commit(temp, ".mp4");

        await using var worker = h.CreateContext();
        await using var swap = await worker.Database.BeginTransactionAsync();
        await worker.BetaVideos.Where(v => v.Id == clip).ExecuteUpdateAsync(s => s.SetProperty(v => v.StoragePath, swapped));
        var takeDown = PostgresMembershipTests.Capture(GymBarTests.BarsAs(h, w.Owner).TakeDownAsync(w.GymId, userId));
        await using (var watcher = h.CreateContext())
        {
            await PostgresMembershipTests.WaitForLockWaitersAsync(watcher, 1, takeDown);
        }

        await swap.CommitAsync();
        h.BetaStorage.Delete(old); // As the worker does after its write.

        Assert.Null(await takeDown);
        BetaVideoDeletionTests.AssertStoreIsEmpty(h);
    }
}
