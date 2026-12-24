// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;
using NSubstitute;

namespace Blocwerk.Core.Tests.Gyms;

/// <summary>The files of the clips a gym takes down after a bar.</summary>
public sealed class GymTakeDownFilesTests
{
    [Fact]
    public async Task NothingOfTheClipsStaysInTheStore()
    {
        using var h = new WallTestHarness();
        var (w, barId, _) = await BarredWithClipsAsync(h, clips: 2);

        Assert.Equal(2, await GymBarTests.BarsAs(h, w.Owner).TakeDownAsync(w.GymId, barId));

        BetaVideoDeletionTests.AssertStoreIsEmpty(h);
    }

    [Fact]
    public async Task AFileThatCannotBeRemoved_StopsNeitherTheTakeDownNorTheOtherFiles()
    {
        using var h = new WallTestHarness();
        var (w, barId, clips) = await BarredWithClipsAsync(h, clips: 2);
        var store = Substitute.For<IBetaVideoStorage>();
        store.When(s => s.Delete(Arg.Any<string?>())).Do(_ => throw new IOException("disk"));

        Assert.Equal(2, await GymBarTests.BarsAs(h, w.Owner, storage: store).TakeDownAsync(w.GymId, barId));

        foreach (var clip in clips)
        {
            store.Received(1).DeleteHlsDirectory(clip);
        }

        await using var db = h.CreateContext();
        Assert.Equal(0, await db.BetaVideos.IgnoreQueryFilters().CountAsync());
        Assert.Equal($"2 videos in section {w.SectionId}", (await db.GymLog.SingleAsync(e => e.Type == GymLogType.ContentTakenDown)).Details);
    }

    [Fact]
    public async Task WithoutItsEntryInTheGymsLog_NoClipIsTakenDown()
    {
        using var h = new WallTestHarness();
        var (w, userId, clips) = await BarredWithClipsAsync(h, clips: 1);
        var contexts = Substitute.For<IDbContextFactory<BlocwerkDbContext>>();
        contexts.CreateDbContextAsync(Arg.Any<CancellationToken>()).Returns(_ => ContextWithoutALog(h));

        await Assert.ThrowsAsync<IOException>(() => GymBarTests.BarsAs(h, w.Owner, contexts: contexts).TakeDownAsync(w.GymId, userId));

        var clip = await OldClips.RowAsync(h, Assert.Single(clips));
        Assert.True(File.Exists(h.BetaStorage.ResolvePhysicalPath(clip.StoragePath!)));
        Assert.True(Directory.Exists(h.BetaStorage.GetHlsDirectory(clip.Id)));
    }

    private static BlocwerkDbContext ContextWithoutALog(WallTestHarness h)
    {
        var db = h.CreateContext();
        db.SavingChanges += (_, _) =>
        {
            if (db.ChangeTracker.Entries<GymLogEntry>().Any(e => e.State == EntityState.Added))
            {
                throw new IOException("The log cannot be written.");
            }
        };
        return db;
    }

    /// <summary>Somebody barred from the gym, with converted clips on the section's boulder.</summary>
    internal static async Task<(SectionWorld World, Guid BarId, IReadOnlyList<Guid> Clips)> BarredWithClipsAsync(WallTestHarness h, int clips)
    {
        var w = await SectionKit.WorldAsync(h);
        var user = await GymSectionCleanClipTests.UploaderAsync(h);
        var ids = new List<Guid>();
        for (var i = 0; i < clips; i++)
        {
            ids.Add(await GymSectionCleanClipTests.ConvertedAsync(h, new ClimberKit(h, user), w.BoulderId));
        }

        var bars = GymBarTests.BarsAs(h, w.Owner);
        await bars.BarAsync(w.GymId, ReportTargetKind.BetaVideo, ids[0]);
        return (w, Assert.Single(await bars.ListAsync(w.GymId)).Id, ids);
    }
}
