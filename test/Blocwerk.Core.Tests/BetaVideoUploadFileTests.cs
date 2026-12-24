// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;

namespace Blocwerk.Core.Tests;

/// <summary>An upload that goes wrong deletes its file only when no clip names it.</summary>
public sealed class BetaVideoUploadFileTests
{
    [Fact]
    public async Task TheActivityEntryFails_TheClipAndItsFileStay()
    {
        using var h = new WallTestHarness();
        var boulder = await OldClips.BoulderAsync(h);
        h.ActivityLog.LogAsync(Arg.Any<Guid>(), Arg.Any<Guid?>(), ActivityType.BetaVideoUploaded, Arg.Any<string?>())
            .ThrowsAsync(new IOException("log"));

        var clip = await h.BetaVideoService.AddVideoAsync(boulder, OldClips.Bytes, "video/mp4", null, "new.mp4");

        await h.ActivityLog.Received(1).LogAsync(h.WallId, boulder, ActivityType.BetaVideoUploaded, Arg.Any<string?>());
        OldClips.AssertOnlyStored(h, (await OldClips.RowAsync(h, clip.Id)).StoragePath!);
    }

    /// <summary>The save reports an error, before the row is written or after it.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TheSaveFails_TheFileGoesOnlyWithoutARow(bool afterTheRow)
    {
        using var h = new WallTestHarness();
        var boulder = await OldClips.BoulderAsync(h);
        var contexts = new InterceptedDbContextFactory(h.DbContextFactory.ConnectionString, [new FailingSave(afterTheRow)]);
        var service = new BetaVideoService(contexts, h.CurrentUser, h.ActivityLog, h.BetaStorage, NullLogger<BetaVideoService>.Instance);

        await Assert.ThrowsAsync<IOException>(() => service.AddVideoAsync(boulder, OldClips.Bytes, "video/mp4", null, "new.mp4"));

        await using var db = h.CreateContext();
        var row = await db.BetaVideos.SingleOrDefaultAsync();
        Assert.Equal(afterTheRow, row is not null);
        if (row is null)
        {
            BetaVideoDeletionTests.AssertStoreIsEmpty(h);
        }
        else
        {
            OldClips.AssertOnlyStored(h, row.StoragePath!);
        }
    }

    [Fact]
    public async Task ARefusedUpload_LeavesNoFile()
    {
        using var h = new WallTestHarness();
        await OldClips.BoulderAsync(h);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            h.BetaVideoService.AddVideoAsync(Guid.NewGuid(), OldClips.Bytes, "video/mp4", null, "new.mp4"));

        BetaVideoDeletionTests.AssertStoreIsEmpty(h);
    }

    private sealed class FailingSave(bool afterTheRow) : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default) =>
            afterTheRow ? ValueTask.FromResult(result) : throw new IOException("save");

        public override ValueTask<int> SavedChangesAsync(
            SaveChangesCompletedEventData eventData, int result, CancellationToken cancellationToken = default) =>
            throw new IOException("answer lost");
    }
}
