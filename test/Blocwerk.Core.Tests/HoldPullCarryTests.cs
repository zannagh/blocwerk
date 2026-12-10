// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Detection.Outlines;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Blocwerk.Core.WallUndo;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>
/// Where a pull direction goes besides the edit itself: a new hold, a merge, a split, another panel's photo (of another
/// aspect), link reconciliation, the undo preview, and a refused vector.
/// </summary>
public sealed class HoldPullCarryTests
{
    private static readonly (int Width, int Height) Landscape = (4000, 3000);
    private static readonly (int Width, int Height) Portrait = (3000, 4000);

    [Fact]
    public async Task ANewHold_IsSavedWithThePullTheEditorGaveIt()
    {
        using var h = new WallTestHarness();
        await h.SeedWallAsync(holdCount: 0);
        var pull = new ShapePoint { Dx = 0, Dy = 0.03 };

        var added = await h.WallService.AddHoldAsync(h.WallId, 0.4, 0.4, 0.02, null, pull: pull);
        var panel = await EnrichmentScenario.AddPanelAsync(h, livePhoto: [1, 2, 3]);
        var panelService = new WallPanelService(
            h.DbContextFactory, h.CurrentUser, h.HoldDetection, Substitute.For<IHoldOverlapMatcher>(), NullLogger<WallPanelService>.Instance);
        var onPanel = await panelService.AddPanelHoldAsync(h.WallId, panel, 0.5, 0.5, 0.02, pull: pull);

        await using var db = h.CreateContext();
        Assert.Equal((0.0, 0.03), await PullAsync(db, added.Id));
        Assert.Equal((0.0, 0.03), await PullAsync(db, onPanel));
    }

    [Fact]
    public void AMerge_KeepsTheRemovedHoldsPull_WhenTheKeptOneHasNone_AndNeverHalfOfOne()
    {
        var kept = new Hold();
        HoldMergeRules.MergeFlags(kept, new Hold { PullDx = 0.01, PullDy = 0.02 });
        Assert.Equal((0.01, 0.02), (kept.PullDx, kept.PullDy));

        HoldMergeRules.MergeFlags(kept, new Hold { PullDx = -0.05, PullDy = 0 });
        Assert.Equal((0.01, 0.02), (kept.PullDx, kept.PullDy));
    }

    [Fact]
    public async Task ASplit_GivesTheNewPartThePull()
    {
        using var h = new WallTestHarness();
        var s = await HoldDuplicateScenario.CreateAsync(h);
        var hold = await s.AddHoldAsync(0.30, 0.30, 0.04, auto: true, shape: HoldToolSeed.Octagon(0.04));
        await using (var db = h.CreateContext())
        {
            await db.Holds.Where(x => x.Id == hold).ExecuteUpdateAsync(u => u.SetProperty(x => x.PullDx, 0.0).SetProperty(x => x.PullDy, 0.05));
        }

        var result = await s.MergeSplit().SplitAsync(h.WallId, hold, [new(0.31, 0.20), new(0.31, 0.40)], []);

        var holds = await s.HoldsAsync();
        Assert.Equal((0.0, 0.05), (holds[result.OtherHoldId].PullDx, holds[result.OtherHoldId].PullDy));
    }

    [Fact]
    public void ADiagonal_KeepsItsPixelAngle_OnAPhotoOfAnotherAspect()
    {
        // 45° on a 4:3 photo: as many pixels across as down.
        var (dx, dy) = HoldPullConversion.Convert(0.01, 0.01 * 4 / 3, Landscape, Portrait);

        var angle = Math.Atan2(dy!.Value * Portrait.Height, dx!.Value * Portrait.Width) * 180 / Math.PI;
        Assert.Equal(45, angle, 6);
        Assert.Equal(Math.Sqrt(2) * 0.01, Math.Sqrt(Math.Pow(dx.Value, 2) + Math.Pow(dy.Value * Portrait.Height / Portrait.Width, 2)), 9);
        Assert.Equal((0.01, 0.02), HoldPullConversion.Convert(0.01, 0.02, Landscape, null));
    }

    [Fact]
    public void ATwin_GetsThePullTurnedForItsPhoto()
    {
        var (a, b) = (Guid.NewGuid(), Guid.NewGuid());
        var before = new Hold { WallPanelId = a };
        var edited = new Hold { WallPanelId = a, PullDx = 0.01, PullDy = 0.01 * 4 / 3 };
        var twin = new Hold { WallPanelId = b };

        Assert.True(HoldPropertySync.CopyChangedAppearance(before, edited, twin, new Dictionary<Guid, (int, int)> { [a] = Landscape, [b] = Portrait }));

        Assert.Equal(45, Math.Atan2(twin.PullDy!.Value * Portrait.Height, twin.PullDx!.Value * Portrait.Width) * 180 / Math.PI, 6);
    }

    [Fact]
    public void LinkReconciliation_FillsAMissingPull_Converted_AndKeepsOneThatIsSet()
    {
        var (a, b, c) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var first = new Hold { WallPanelId = a, PullDx = 0.01, PullDy = 0.01 * 4 / 3 };
        var empty = new Hold { WallPanelId = b };
        var own = new Hold { WallPanelId = c, PullDx = -0.02, PullDy = 0 };
        var sizes = new Dictionary<Guid, (int, int)> { [a] = Landscape, [b] = Portrait, [c] = Portrait };

        LinkedHoldSyncRules.Apply([first, empty, own], new HoldSyncReport(), sizes);

        Assert.Equal(45, Math.Atan2(empty.PullDy!.Value * Portrait.Height, empty.PullDx!.Value * Portrait.Width) * 180 / Math.PI, 6);
        Assert.Equal((-0.02, 0.0), (own.PullDx, own.PullDy));
    }

    [Fact]
    public void TheUndoPrint_SeesAPullOnlyEdit_AndIsUnchangedForAHoldWithout()
    {
        var hold = new Hold { X = 0.3, Y = 0.4, Radius = 0.02, Name = "Jug" };
        var withoutPull = WallStateReader.Print(hold);

        hold.PullDx = 0;
        hold.PullDy = 0.02;

        Assert.NotEqual(withoutPull, WallStateReader.Print(hold));
        hold.PullDx = hold.PullDy = null;
        Assert.Equal(withoutPull, WallStateReader.Print(hold));
    }

    [Fact]
    public async Task AnInvalidVector_IsRefused_AndTheStoredPullStays()
    {
        using var h = new WallTestHarness();
        var hold = (await h.SeedWallAsync(holdCount: 1))[0];
        var edit = new HoldEdit { X = hold.X, Y = hold.Y, Radius = hold.Radius };
        await h.WallService.UpdateHoldAsync(hold.Id, edit with { Pull = FieldUpdate<ShapePoint?>.Set(new ShapePoint { Dx = 0, Dy = 0.03 }) });

        await Assert.ThrowsAsync<UserFacingException>(() =>
            h.WallService.UpdateHoldAsync(hold.Id, edit with { Pull = FieldUpdate<ShapePoint?>.Set(new ShapePoint { Dx = 0, Dy = 0 }) }));

        await using var db = h.CreateContext();
        Assert.Equal((0.0, 0.03), await PullAsync(db, hold.Id));
    }

    private static async Task<(double?, double?)> PullAsync(BlocwerkDbContext db, Guid id) =>
        await db.Holds.AsNoTracking().Where(x => x.Id == id).Select(x => ValueTuple.Create(x.PullDx, x.PullDy)).SingleAsync();
}
