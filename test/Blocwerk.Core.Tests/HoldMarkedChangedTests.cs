// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Web.Controllers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>"Marked as changed" is a field of its own: only the mark sets it, a second mark forgets nothing, and it can be taken back.</summary>
public sealed class HoldMarkedChangedTests
{
    [Fact]
    public async Task AHoldUnderReviewForAnotherReason_IsNotMarked_AndItsFirstMarkForgetsThePull()
    {
        using var h = new WallTestHarness();
        var (centre, side) = await SeedAsync(h);
        await SetAsync(h, x => x.NeedsReview = true);
        Assert.False(DevicePanelHold.From(await GetAsync(h, centre)).MarkedChanged);

        await h.WallService.MarkHoldModifiedAsync(centre);

        foreach (var id in new[] { centre, side })
        {
            var hold = await GetAsync(h, id);
            Assert.Equal((true, true, null), (hold.NeedsReview, hold.MarkedChanged, hold.PullDx));
            Assert.True(DevicePanelHold.From(hold).MarkedChanged);
        }
    }

    [Fact]
    public async Task ASecondMark_KeepsWhatWasSetSinceTheFirst()
    {
        using var h = new WallTestHarness();
        var (centre, side) = await SeedAsync(h);
        await h.WallService.MarkHoldModifiedAsync(centre);
        await SetAsync(h, x => (x.PullDx, x.PullDy, x.SqueezeDx, x.SqueezeDy, x.WidthMm) = (0, 0.05, 0.01, 0, 80));

        await h.WallService.MarkHoldModifiedAsync(centre);

        foreach (var id in new[] { centre, side })
        {
            var hold = await GetAsync(h, id);
            Assert.Equal((true, 0.05, 0.01, 80), (hold.MarkedChanged, hold.PullDy, hold.SqueezeDx, hold.WidthMm));
        }
    }

    [Fact]
    public async Task TakingItBack_ClearsBothHolds_AndANewMarkForgetsAgain()
    {
        using var h = new WallTestHarness();
        var (centre, side) = await SeedAsync(h);
        await h.WallService.MarkHoldModifiedAsync(centre);

        await h.WallService.RestoreBouldersForUnchangedHoldAsync(centre);

        foreach (var id in new[] { centre, side })
        {
            var hold = await GetAsync(h, id);
            Assert.Equal((false, false), (hold.NeedsReview, hold.MarkedChanged));
        }

        await SetAsync(h, x => (x.PullDx, x.PullDy) = (0, 0.05));
        await h.WallService.MarkHoldModifiedAsync(centre);

        Assert.Null((await GetAsync(h, centre)).PullDx);
    }

    [Fact]
    public async Task AMarkWhoseReviewFlagAnOlderServerCleared_CountsAsNone()
    {
        using var h = new WallTestHarness();
        var (centre, _) = await SeedAsync(h);
        await SetAsync(h, x => (x.MarkedChanged, x.NeedsReview) = (true, false));
        Assert.False(DevicePanelHold.From(await GetAsync(h, centre)).MarkedChanged);

        await h.WallService.MarkHoldModifiedAsync(centre);

        var hold = await GetAsync(h, centre);
        Assert.Equal((true, null), (hold.IsMarkedChanged, hold.PullDx));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AWallUpdate_CarriesTheReviewFlagOn_ButNotTheMark(bool foundAgain)
    {
        using var h = new WallTestHarness();
        var (centre, _) = await SeedAsync(h);
        await h.WallService.MarkHoldModifiedAsync(centre);
        WallPanel staged = new() { WallId = h.WallId, Generation = 1, StagedPhoto = [3], StagedPhotoContentType = "image/jpeg" };
        Hold found = new() { WallId = h.WallId, WallPanelId = staged.Id, X = 0.3, Y = 0.3, Radius = 0.02, Generation = 1, IsAutoDetected = true };
        await using (var db = h.CreateContext())
        {
            db.AddRange(staged, found);
            await db.SaveChangesAsync();
        }

        var update = new WallBigUpdateService(
            h.DbContextFactory, h.CurrentUser, h.HoldDetection, Substitute.For<IHoldOverlapMatcher>(), NullLogger<WallBigUpdateService>.Instance);
        await update.PromoteAsync(
            h.WallId, new BigUpdateConfirmation([new CarryoverDecision(centre, CarryKind.Carried, foundAgain ? found.Id : null)], [], [], []));

        await using var check = h.CreateContext();
        var successor = (await check.HoldGenerationLinks.SingleAsync(l => l.OldHoldId == centre)).NewHoldId!.Value;
        var hold = await GetAsync(h, successor);
        Assert.Equal((true, false), (hold.NeedsReview, hold.MarkedChanged));
        Assert.True((await GetAsync(h, centre)).MarkedChanged);
    }

    /// <summary>One hold on the centre's photo and on the one beside, linked, both with a pull.</summary>
    private static async Task<(Guid Centre, Guid Side)> SeedAsync(WallTestHarness h)
    {
        await h.SeedWallAsync(holdCount: 0);
        WallPanel centre = new() { WallId = h.WallId, Generation = 0, Photo = [1], PhotoContentType = "image/jpeg" };
        WallPanel side = new() { WallId = h.WallId, Col = 1, Generation = 0, Photo = [2], PhotoContentType = "image/jpeg" };
        var (a, b) = (Mounted(h, centre), Mounted(h, side));
        await using var db = h.CreateContext();
        db.AddRange(centre, side, a, b);
        db.HoldLinks.Add(new HoldLink { WallId = h.WallId, HoldAId = a.Id, HoldBId = b.Id });
        await db.SaveChangesAsync();
        return (a.Id, b.Id);
    }

    private static Hold Mounted(WallTestHarness h, WallPanel panel) =>
        new() { WallId = h.WallId, WallPanelId = panel.Id, X = 0.3, Y = 0.3, Radius = 0.02, PullDx = 0, PullDy = 0.03 };

    private static async Task SetAsync(WallTestHarness h, Action<Hold> change)
    {
        await using var db = h.CreateContext();
        (await db.Holds.Where(x => x.WallId == h.WallId).ToListAsync()).ForEach(change);
        await db.SaveChangesAsync();
    }

    private static async Task<Hold> GetAsync(WallTestHarness h, Guid id)
    {
        await using var db = h.CreateContext();
        return await db.Holds.AsNoTracking().SingleAsync(x => x.Id == id);
    }
}
