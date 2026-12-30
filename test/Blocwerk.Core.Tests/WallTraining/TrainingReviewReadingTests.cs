// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.WallTraining;
using Blocwerk.Core.WallTraining.Bundles;
using Blocwerk.Web.Components.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using SkiaSharp;

namespace Blocwerk.Core.Tests.WallTraining;

/// <summary>What the review reads and how often, and what a failed or outdated decision leaves behind.</summary>
public sealed class TrainingReviewReadingTests : IDisposable
{
    private readonly WallTestHarness h = new();
    private readonly TrainingReviewCache cache = new();

    public void Dispose() => h.Dispose();

    [Fact]
    public async Task ASecondLoad_AndADecision_OpenNoBundleAgain()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var first = await ConfirmedAsync(s, 1);
        await ConfirmedAsync(s, 2);
        s.ActAs(s.Admin);
        var files = new CountingFileStore(s.Store.Files);
        var store = new TrainingFileStore(files);

        await Review(s, store).ListAsync();
        await Review(s, store).ThumbnailAsync(first);
        var opened = files.Opened;
        Assert.Equal(3, opened);

        var again = await Review(s, store).ListAsync();
        await Review(s, store).ThumbnailAsync(first);
        await Review(s, store).DecideWaitingAsync([first], approve: true);
        await Review(s, store).ListAsync();
        await Review(s, store).ListAsync(decided: true);
        await Review(s, store).CountsAsync();

        Assert.All(again, item => Assert.NotNull(item.Shapes));
        Assert.Equal(opened, files.Opened);
    }

    [Fact]
    public async Task TheSmallPicture_IsSmall_ForAdministratorsOnly_AndGoneOnceWithdrawn()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var bundleId = await ConfirmedAsync(s, 1);
        s.ActAs(s.Admin);

        using var full = SKBitmap.Decode(await Review(s, s.Store).ImageAsync(bundleId));
        using var small = SKBitmap.Decode(await Review(s, s.Store).ThumbnailAsync(bundleId));
        Assert.Equal(Math.Min(TrainingReviewThumbnail.LongSide, Math.Max(full.Width, full.Height)), Math.Max(small.Width, small.Height));

        s.ActAs(s.Trainer);
        await Assert.ThrowsAnyAsync<UnauthorizedAccessException>(() => Review(s, s.Store).ThumbnailAsync(bundleId));
        Guid project;
        await using (var db = h.CreateContext())
        {
            project = (await db.TrainingBundles.SingleAsync()).ProjectId;
        }

        await s.Bundles().WithdrawAsync(project);
        s.ActAs(s.Admin);
        Assert.Null(await Review(s, s.Store).ThumbnailAsync(bundleId));
    }

    [Fact]
    public async Task SeveralTogether_ThatFailHalfway_DecideNothing()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var ids = new[] { await ConfirmedAsync(s, 1), await ConfirmedAsync(s, 2) };
        s.ActAs(s.Admin);
        await using (var db = h.CreateContext())
        {
            // The database refuses the second write, as a lost connection would.
            await db.Database.ExecuteSqlRawAsync(
                "CREATE TRIGGER one_only BEFORE UPDATE ON TrainingBundles WHEN (SELECT COUNT(*) FROM TrainingBundles WHERE ApprovedAt IS NOT NULL) > 0 "
                + "BEGIN SELECT RAISE(ABORT, 'no'); END");
        }

        await Assert.ThrowsAnyAsync<Exception>(() => Review(s, s.Store).DecideWaitingAsync(ids, approve: true));

        Assert.Equal(new TrainingReviewCounts(2, 0, 0, 0), await Review(s, s.Store).CountsAsync());
    }

    [Fact]
    public async Task AChange_AgainstADecisionNoLongerShown_IsRefused()
    {
        using var s = await TrainingScenario.SeedAsync(h);
        var bundleId = await ConfirmedAsync(s, 1);
        s.ActAs(s.Admin);
        await Review(s, s.Store).DecideWaitingAsync([bundleId], approve: true);
        var shown = Assert.Single(await Review(s, s.Store).ListAsync(decided: true));
        Assert.True(await Review(s, s.Store).RejectAsync(bundleId, seen: shown.DecidedAt));

        Assert.False(await Review(s, s.Store).ApproveAsync(bundleId, shown.DecidedAt));

        Assert.True(Assert.Single(await Review(s, s.Store).ListAsync(decided: true)).Rejected);
    }

    [Fact]
    public void AnUndecidedVersion_WithANewerOne_ReadsAsReplaced()
    {
        var old = new TrainingBundleItem(Guid.NewGuid(), 1, DateTimeOffset.UnixEpoch, false, false, false);
        var newer = old with { Id = Guid.NewGuid(), Version = 2 };

        Assert.Equal("replaced by a newer version", TrainingReviewText.Status(old, [old, newer]));
        Assert.Equal("waiting for an administrator", TrainingReviewText.Status(newer, [old, newer]));
        Assert.Equal("waiting for an administrator", TrainingReviewText.Status(old, [old, newer with { Withdrawn = true }]));
        Assert.Equal("approved for training", TrainingReviewText.Status(old with { Approved = true }, [old, newer]));
    }

    [Fact]
    public void WhatIsKept_IsBounded_AndRunsOut()
    {
        var clock = new SweepTestClock();
        var kept = new TrainingReviewCache(clock, capacity: 2);
        var ids = new[] { Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid() };
        foreach (var id in ids)
        {
            clock.Now += TimeSpan.FromSeconds(1);
            kept.Set(id, "picture");
        }

        Assert.Null(kept.Get<string>(ids[0]));
        Assert.NotNull(kept.Get<string>(ids[2]));

        clock.Now += TrainingReviewCache.Kept + TimeSpan.FromSeconds(1);
        Assert.Null(kept.Get<string>(ids[2]));
    }

    private TrainingReviewService Review(TrainingScenario s, TrainingFileStore store) =>
        new(s.Harness.DbContextFactory, s.Gate(), store, cache, NullLogger<TrainingReviewService>.Instance);

    private async Task<Guid> ConfirmedAsync(TrainingScenario s, int seed)
    {
        s.ActAs(s.Trainer);
        var id = await s.ReadyAsync(seed);
        await s.Bundles().ConfirmAsync(id, await s.StampAsync(id));
        await using var db = h.CreateContext();
        return (await db.TrainingBundles.SingleAsync(b => b.ProjectId == id)).Id;
    }
}
