// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.Demo;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>A deleted boulder or wall takes the files of its clips along, once the deletion stands, and no other clip's.</summary>
public sealed class ClipsOfDeletedBouldersTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DeletingABoulder_DeletesOnlyItsFiles(bool uploaderIsHidden)
    {
        using var h = new WallTestHarness();
        var (gone, kept) = await TwoBouldersAsync(h);
        if (uploaderIsHidden)
        {
            var hidden = await h.AddMemberAsync("hidden@test", WallRole.Member);
            await using var db = h.CreateContext();
            await db.BetaVideos.ExecuteUpdateAsync(s => s.SetProperty(v => v.UploadedByUserId, hidden.Id));
            h.DbContextFactory.HiddenAccountIds = [hidden.Id];
        }

        await h.BoulderService.DeleteBoulderAsync(gone.BoulderId);

        AssertGone(h, gone);
        AssertStored(h, kept);
    }

    [Fact]
    public async Task DeletingAWall_DeletesTheFilesOfAllItsBoulders()
    {
        using var h = new WallTestHarness();
        await TwoBouldersAsync(h);

        await h.WallService.DeleteWallAsync(h.WallId);

        BetaVideoDeletionTests.AssertStoreIsEmpty(h);
    }

    [Fact]
    public async Task RefreshingADemo_DeletesTheFilesOfItsOldBoulders_NotTheSources()
    {
        using var h = new WallTestHarness();
        var source = await DemoSourceScenario.SeedAsync(h);
        var demo = await DemoSourceScenario.CopyAsync(h);
        var kept = await StoreClipAsync(h, source.Published);
        await using var db = h.CreateContext();
        var old = await StoreClipAsync(h, await db.Boulders.IgnoreQueryFilters().Where(b => b.WallId == demo.WallId).Select(b => b.Id).FirstAsync());

        await DemoSourceScenario.RefreshAsync(h, demo.WallId);

        AssertGone(h, old);
        AssertStored(h, kept);
    }

    /// <summary>
    /// A reverted deletion brings the boulder back without its clips, so their files need not wait for that. Taking the
    /// return back again deletes the boulder once more: refused for a clip it has got since, unless forced.
    /// </summary>
    [Fact]
    public async Task ForcedRevertThatDeletesABoulder_DeletesItsFiles()
    {
        using var h = new WallTestHarness();
        var (gone, kept) = await TwoBouldersAsync(h);
        var journal = new ChangeJournal();
        var contexts = new JournallingDbContextFactory(h.DbContextFactory.ConnectionString, journal);
        var reverter = new ChangeJournalReverter(contexts, journal, h.BetaStorage);
        var deletion = await JournalledDeletionAsync(h, contexts, journal, gone);
        AssertGone(h, gone);

        Assert.True((await reverter.RevertBatchAsync(deletion)).Reverted);
        await using (var db = h.CreateContext())
        {
            Assert.True(await db.Boulders.AnyAsync(b => b.Id == gone.BoulderId));
            Assert.False(await db.BetaVideos.AnyAsync(v => v.BoulderId == gone.BoulderId));
        }

        var later = await StoreClipAsync(h, gone.BoulderId);
        var restored = await BatchAsync(h, "revert:deletion");
        Assert.False((await reverter.RevertBatchAsync(restored)).Reverted);
        AssertStored(h, later);
        Assert.True((await reverter.RevertBatchAsync(restored, force: true)).Reverted);

        AssertGone(h, later);
        AssertStored(h, kept);
    }

    /// <summary>A replay has no clip store to clean: even forced, it leaves a boulder with a clip alone.</summary>
    [Fact]
    public async Task ForcedReplayOfADeletion_LeavesABoulderWithAClip()
    {
        using var h = new WallTestHarness();
        var (gone, _) = await TwoBouldersAsync(h);
        var journal = new ChangeJournal();
        var contexts = new JournallingDbContextFactory(h.DbContextFactory.ConnectionString, journal);
        var deletion = await JournalledDeletionAsync(h, contexts, journal, gone);
        var package = await new ChangeJournalExporter(contexts).ExportBatchesAsync([deletion]);
        Assert.True((await new ChangeJournalReverter(contexts, journal, h.BetaStorage).RevertBatchAsync(deletion)).Reverted);
        var later = await StoreClipAsync(h, gone.BoulderId);

        var report = await new ChangeJournalReplayer(contexts, journal).ImportReplayAsync(package, dryRun: false, force: true);

        Assert.Contains(report.Rows, r => r is { EntityType: nameof(Boulder), Outcome: ChangeJournalReplayOutcome.Conflict });
        await using var db = h.CreateContext();
        Assert.True(await db.BetaVideos.AnyAsync(v => v.Id == later.ClipId));
        AssertStored(h, later);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ADeletionThatFails_KeepsRowsAndFiles(bool wholeWall)
    {
        using var h = new WallTestHarness();
        var (first, second) = await TwoBouldersAsync(h);
        var contexts = new InterceptedDbContextFactory(h.DbContextFactory.ConnectionString, [new FailingSave()]);

        await Assert.ThrowsAsync<IOException>(() => wholeWall
            ? new WallService(contexts, h.CurrentUser, h.HoldDetection, h.ActivityLog, NullLogger<WallService>.Instance, clipStorage: h.BetaStorage)
                .DeleteWallAsync(h.WallId)
            : OwnBoulderService(h, contexts).DeleteBoulderAsync(first.BoulderId));

        await using var db = h.CreateContext();
        Assert.Equal(2, await db.BetaVideos.CountAsync());
        AssertStored(h, first);
        AssertStored(h, second);
    }

    [Fact]
    public async Task AFileThatCannotBeDeleted_DoesNotFailTheDeletion()
    {
        using var h = new WallTestHarness();
        var (gone, _) = await TwoBouldersAsync(h);
        var stuck = Substitute.For<IBetaVideoStorage>();
        stuck.When(s => s.Delete(Arg.Any<string?>())).Do(_ => throw new IOException("busy"));

        await OwnBoulderService(h, h.DbContextFactory, stuck).DeleteBoulderAsync(gone.BoulderId);

        stuck.Received(1).Delete(gone.File);
        stuck.Received(1).DeleteHlsDirectory(gone.ClipId);
        await using var db = h.CreateContext();
        Assert.False(await db.Boulders.AnyAsync(b => b.Id == gone.BoulderId));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DeletedDuringAConversion_TheNewFilesGoToo(bool wholeWall)
    {
        using var h = new WallTestHarness();
        var boulder = await OldClips.BoulderAsync(h);
        var clip = await OldClips.AddAsync(h, boulder);
        var transcoder = new FakeTranscoder
        {
            OnPoster = () => wholeWall ? h.WallService.DeleteWallAsync(h.WallId) : h.BoulderService.DeleteBoulderAsync(boulder),
        };

        await OldClips.Normalizer(h, transcoder).ProcessAsync(clip, default);

        Assert.Equal(1, transcoder.HlsCalls);
        BetaVideoDeletionTests.AssertStoreIsEmpty(h);
    }

    /// <summary>A stored clip with a file and a ladder, whoever may upload there.</summary>
    internal static async Task<StoredClip> StoreClipAsync(WallTestHarness h, Guid boulder)
    {
        var temp = h.BetaStorage.CreateTempPath(".mp4");
        await File.WriteAllBytesAsync(temp, FakeTranscoder.Encoded);
        var clip = new BetaVideo
        {
            BoulderId = boulder, UploadedByUserId = h.Owner.Id, ContentType = "video/mp4", StoragePath = h.BetaStorage.Commit(temp, ".mp4"),
            EncodingStatus = BetaVideoEncodingStatus.Ready, HasHls = true,
        };
        var ladder = h.BetaStorage.GetHlsDirectory(clip.Id);
        Directory.CreateDirectory(ladder);
        await File.WriteAllBytesAsync(Path.Combine(ladder, "0.ts"), FakeTranscoder.Encoded);
        await using var db = h.CreateContext();
        db.BetaVideos.Add(clip);
        await db.SaveChangesAsync();
        return new StoredClip(boulder, clip.Id, clip.StoragePath);
    }

    private static async Task<(StoredClip First, StoredClip Second)> TwoBouldersAsync(WallTestHarness h)
    {
        var first = await OldClips.BoulderAsync(h);
        var second = await VisitFixture.SeedBoulderAsync(h, h.WallId);
        return (await StoreClipAsync(h, first), await StoreClipAsync(h, second));
    }

    private static BoulderService OwnBoulderService(
        WallTestHarness h, IDbContextFactory<BlocwerkDbContext> contexts, IBetaVideoStorage? storage = null) =>
        new(contexts, h.CurrentUser, h.ActivityLog, NullLogger<BoulderService>.Instance, clipStorage: storage ?? h.BetaStorage);

    private static async Task<Guid> JournalledDeletionAsync(
        WallTestHarness h, IDbContextFactory<BlocwerkDbContext> contexts, ChangeJournal journal, StoredClip gone)
    {
        using (journal.BeginBatch("deletion", ChangeJournalScopeKind.Wall, h.WallId))
        {
            await OwnBoulderService(h, contexts).DeleteBoulderAsync(gone.BoulderId);
        }

        return await BatchAsync(h, "deletion");
    }

    private static async Task<Guid> BatchAsync(WallTestHarness h, string label)
    {
        await using var db = h.CreateContext();
        return await db.ChangeJournalBatches.Where(b => b.Label == label).Select(b => b.Id).SingleAsync();
    }

    private static void AssertGone(WallTestHarness h, StoredClip clip)
    {
        Assert.False(File.Exists(h.BetaStorage.ResolvePhysicalPath(clip.File)));
        Assert.False(Directory.Exists(h.BetaStorage.GetHlsDirectory(clip.ClipId)));
    }

    private static void AssertStored(WallTestHarness h, StoredClip clip)
    {
        Assert.True(File.Exists(h.BetaStorage.ResolvePhysicalPath(clip.File)));
        Assert.True(Directory.Exists(h.BetaStorage.GetHlsDirectory(clip.ClipId)));
    }

    /// <summary>What a test stored for one clip.</summary>
    internal sealed record StoredClip(Guid BoulderId, Guid ClipId, string File);

    private sealed class FailingSave : SaveChangesInterceptor
    {
        public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
            DbContextEventData eventData, InterceptionResult<int> result, CancellationToken cancellationToken = default) =>
            throw new IOException("save");
    }
}
