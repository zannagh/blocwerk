// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Web.Controllers;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests;

/// <summary>What a hold added in the app sits on: the hold the app names, the wall, or (as before) what the rule finds.</summary>
public sealed class DevicePanelHoldAddBaseTests
{
    private const double Large = 0.12;

    [Fact]
    public async Task ANewHold_SitsOnTheHoldTheAppNames_AlsoWhereTheRuleFindsNone()
    {
        using var f = await SeededAsync();
        var hold = Add(0.1, 0.1, on: f.Edge.Id);

        var saved = await SaveAsync(f, hold);

        Assert.Equal(f.Edge.Id, Base(saved, hold));
    }

    [Fact]
    public async Task ANewHold_SitsOnAnotherNewOne_WhateverTheirOrder()
    {
        using var f = await SeededAsync();
        var bottom = Add(0.1, 0.1);
        var middle = Add(0.2, 0.8, on: bottom.ClientId);
        var top = Add(0.8, 0.1, on: middle.ClientId);

        var saved = await SaveAsync(f, top, middle, bottom);

        Assert.Equal(saved.SavedIds[middle.ClientId], Base(saved, top));
        Assert.Equal(saved.SavedIds[bottom.ClientId], Base(saved, middle));
        Assert.Null(Base(saved, bottom));
    }

    [Fact]
    public async Task WithoutABase_TheRuleDecides_AndUnstackKeepsTheHoldOnTheWall()
    {
        using var f = await SeededAsync();
        var volume = Add(0.2, 0.2, Large);
        var ruled = Add(0.2, 0.2);
        var onTheWall = Add(0.22, 0.2, unstack: true);

        // The volume comes last: it takes what lies on it, except the hold that was left on the wall.
        var saved = await SaveAsync(f, onTheWall, ruled, volume);

        Assert.Equal(saved.SavedIds[volume.ClientId], Base(saved, ruled));
        Assert.Null(Base(saved, onTheWall));
    }

    /// <summary>By the rule the small hold would sit on the new large one; the app says it is the other way round.</summary>
    [Fact]
    public async Task ALargeNewHoldOnASmallOne_StaysOnIt()
    {
        using var f = await SeededAsync();
        var volume = Add(0.5, 0.5, Large, on: f.Centre.Id);

        var saved = await SaveAsync(f, volume);

        Assert.Equal(f.Centre.Id, Base(saved, volume));
        Assert.Null(saved.Holds.Single(h => h.Id == f.Centre.Id).StackedOnHoldId);
    }

    [Fact]
    public async Task ABaseOnAnotherPhoto_AndHoldsThatSitOnEachOther_AreRefused_BeforeAnythingIsWritten()
    {
        using var f = await SeededAsync();
        await using var db = f.Harness.CreateContext();
        var elsewhere = await db.Holds.Where(h => h.WallPanelId != f.PanelId).Select(h => h.Id).SingleAsync();
        var (one, two) = (Add(0.1, 0.1), Add(0.2, 0.8));
        (one.StackedOnHoldId, two.StackedOnHoldId) = (two.ClientId, one.ClientId);

        Assert.Equal(DevicePanelHoldsController.BaseElsewhere, await RefusalAsync(f, Add(0.1, 0.1), Add(0.2, 0.8, on: elsewhere)));
        Assert.Equal(DevicePanelHoldBatchRequest.BasesInACircle, await RefusalAsync(f, one, two));
        Assert.Equal(2, (await ListAsync(f)).Count);
    }

    /// <summary>A hold that sits on one with too long a name is left out with it: it would be saved as something else.</summary>
    [Fact]
    public async Task ANewHoldOnARefusedOne_IsLeftOutToo_AndTheRestIsSaved()
    {
        using var f = await SeededAsync();
        var refused = Add(0.1, 0.1);
        refused.Name = new string('x', 500);
        var (onIt, other) = (Add(0.2, 0.8, on: refused.ClientId), Add(0.8, 0.1));

        var batch = new DevicePanelHoldBatchRequest { Added = [onIt, refused, other] };
        var failed = DevicePanelHoldsControllerTests.Value<DevicePanelHoldBatchFailed>(
            await DevicePanelHoldsControllerTests.Controller(f).Save(f.Harness.WallId, f.PanelId, batch, default), 400);

        Assert.Equal(new[] { refused.ClientId, onIt.ClientId }.Order(), failed.Saved.Refused.Keys.Order());
        Assert.Equal(DevicePanelHoldsController.BaseRefused, failed.Saved.Refused[onIt.ClientId]);
        Assert.Equal([other.ClientId], failed.Saved.SavedIds.Keys);
    }

    /// <summary>The answer was lost and the batch comes again: its base was deleted by it, and a new hold by somebody else.</summary>
    [Fact]
    public async Task TheSameBatchSentAgain_IsDone_AlsoWhenTheBaseOrTheHoldIsGoneMeanwhile()
    {
        using var f = await SeededAsync();
        var (onEdge, onTheWall) = (Add(0.1, 0.1, on: f.Edge.Id), Add(0.2, 0.8, unstack: true));
        var batch = new DevicePanelHoldBatchRequest { Added = [onEdge, onTheWall], Deleted = [f.Edge.Id] };
        var first = await SaveAsync(f, batch);
        await using (var db = f.Harness.CreateContext())
        {
            await db.Holds.Where(h => h.Id == first.SavedIds[onTheWall.ClientId]).ExecuteDeleteAsync();
        }

        var again = await SaveAsync(f, batch);

        Assert.Equal(first.SavedIds.OrderBy(p => p.Key), again.SavedIds.OrderBy(p => p.Key));
        Assert.Null(Base(again, onEdge));
        Assert.Equal(2, again.Holds.Count); // the centre hold and the one that sat on the deleted hold

        var later = Add(0.8, 0.1, on: onTheWall.ClientId);
        Assert.Null(Base(await SaveAsync(f, onTheWall, later), later));
    }

    private static async Task<PanelCropFixture> SeededAsync()
    {
        var f = new PanelCropFixture();
        await f.SeedAsync();
        return f;
    }

    private static DevicePanelHoldAdd Add(double x, double y, double radius = 0.02, Guid? on = null, bool unstack = false) => new()
    {
        ClientId = Guid.NewGuid(),
        X = x,
        Y = y,
        Radius = radius,
        ShapePoints = radius < Large ? null : ShapePoint.DefaultOctagon(radius),
        StackedOnHoldId = on,
        Unstack = unstack,
    };

    private static Guid? Base(DevicePanelHoldBatchResponse saved, DevicePanelHoldAdd hold) =>
        saved.Holds.Single(h => h.Id == saved.SavedIds[hold.ClientId]).StackedOnHoldId;

    private static Task<DevicePanelHoldBatchResponse> SaveAsync(PanelCropFixture f, params DevicePanelHoldAdd[] added) =>
        SaveAsync(f, new DevicePanelHoldBatchRequest { Added = added });

    private static async Task<DevicePanelHoldBatchResponse> SaveAsync(PanelCropFixture f, DevicePanelHoldBatchRequest batch) =>
        DevicePanelHoldsControllerTests.Value<DevicePanelHoldBatchResponse>(
            await DevicePanelHoldsControllerTests.Controller(f).Save(f.Harness.WallId, f.PanelId, batch, default), 200);

    private static async Task<string> RefusalAsync(PanelCropFixture f, params DevicePanelHoldAdd[] added)
    {
        var batch = new DevicePanelHoldBatchRequest { Added = added };
        return DevicePanelHoldsControllerTests.Value<ApiErrorResponse>(
            await DevicePanelHoldsControllerTests.Controller(f).Save(f.Harness.WallId, f.PanelId, batch, default), 400).Message;
    }

    private static async Task<IReadOnlyList<DevicePanelHold>> ListAsync(PanelCropFixture f) =>
        DevicePanelHoldsControllerTests.Ok(await DevicePanelHoldsControllerTests.Controller(f).List(f.Harness.WallId, f.PanelId, default));
}
