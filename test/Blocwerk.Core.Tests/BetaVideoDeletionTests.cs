// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.Membership;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests;

/// <summary>Whoever deletes a clip, its file and its ladder leave the disk with it, but only once the deletion stands.</summary>
public sealed class BetaVideoDeletionTests
{
    [Theory]
    [InlineData("its uploader")]
    [InlineData("a moderator")]
    [InlineData("leaving the wall")]
    [InlineData("removed from the wall")]
    [InlineData("erasing the account")]
    public async Task NothingOfTheClipStays(string by)
    {
        using var h = new WallTestHarness();
        var clip = await ConvertedAsync(h);
        var uploader = h.ActingUser;
        if (by is "a moderator" or "removed from the wall")
        {
            h.ActingUser = h.Owner;
        }

        await (by switch
        {
            "leaving the wall" => Membership(h).LeaveAsync(h.WallId, deleteBetaVideos: true),
            "removed from the wall" => Membership(h).RemoveMemberAsync(h.WallId, uploader.Id),
            "erasing the account" => DeletionFixture.CreateService(h, h.BetaStorage).DeleteAsync(uploader.Id),
            _ => h.BetaVideoService.DeleteVideoAsync(clip),
        });

        await using var db = h.CreateContext();
        Assert.Empty(await db.BetaVideos.IgnoreQueryFilters().ToListAsync());
        AssertStoreIsEmpty(h);
    }

    /// <summary>The worker swaps the file after the erasure has begun, but before its transaction.</summary>
    [Fact]
    public async Task AFileSwappedWhileTheAccountIsErased_GoesToo()
    {
        using var h = new WallTestHarness();
        var clip = await ConvertedAsync(h);
        await ClipStates.PutAsync(h, clip, ClipStates.OldReady);
        var erasure = new ErasureWithAGap(h, async () =>
            Assert.Equal(BetaVideoCleanOutcome.Cleaned, await FakeTranscoder.Cleaner(h, new FakeTranscoder()).CleanAsync(clip, default)));

        await erasure.DeleteAsync(h.ActingUser.Id);

        AssertStoreIsEmpty(h);
    }

    [Fact]
    public async Task ADeletionTakenBack_KeepsTheFiles()
    {
        using var h = new WallTestHarness();
        var clip = await ConvertedAsync(h);
        await using (var db = h.CreateContext())
        {
            await using var transaction = await db.Database.BeginTransactionAsync();
            Assert.Single(await BetaVideoDeletion.DeleteRowsAsync(db, db.BetaVideos.Where(v => v.Id == clip), true, NullLogger.Instance, default));
            await transaction.RollbackAsync();
        }

        Assert.NotNull(await h.BetaVideoService.GetVideoFileAsync(clip));
        Assert.True(Directory.Exists(h.BetaStorage.GetHlsDirectory(clip)));
    }

    [Fact]
    public async Task OutsideATransaction_NothingIsDeleted()
    {
        using var h = new WallTestHarness();
        var clip = await ConvertedAsync(h);
        await using var db = h.CreateContext();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            BetaVideoDeletion.DeleteRowsAsync(db, db.BetaVideos.Where(v => v.Id == clip), true, NullLogger.Instance, default));

        Assert.Equal(1, await db.BetaVideos.CountAsync());
    }

    /// <summary>A member's clip with a ladder; the member is signed in.</summary>
    internal static async Task<Guid> ConvertedAsync(WallTestHarness h)
    {
        var boulder = await OldClips.BoulderAsync(h);
        h.ActingUser = await h.AddMemberAsync("climber@test", WallRole.Member);
        var clip = await OldClips.AddAsync(h, boulder);
        await OldClips.Normalizer(h, new FakeTranscoder()).ProcessAsync(clip, default);
        Assert.True(Directory.Exists(h.BetaStorage.GetHlsDirectory(clip)));
        return clip;
    }

    internal static WallMembershipService Membership(WallTestHarness h) =>
        new(h.DbContextFactory, h.CurrentUser, h.ActivityLog, h.BetaStorage, NullLogger<WallMembershipService>.Instance);

    internal static void AssertStoreIsEmpty(WallTestHarness h)
    {
        var root = Path.GetDirectoryName(h.BetaStorage.GetHlsDirectory(Guid.NewGuid()))!;
        Assert.Empty(Directory.GetFiles(root, "*", SearchOption.AllDirectories));
        Assert.Equal(["tmp"], Directory.GetDirectories(root).Select(Path.GetFileName));
    }

    private sealed class ErasureWithAGap(WallTestHarness h, Func<Task> gap)
        : AccountDeletionService(h.DbContextFactory, h.BetaStorage, h.CurrentUser, NullLogger<AccountDeletionService>.Instance)
    {
        protected override Task OnOwnershipResolvedAsync(CancellationToken ct) => gap();
    }
}
