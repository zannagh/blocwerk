// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace Blocwerk.Core.Tests;

/// <summary>
/// The update calls the centre's hold changed and leaves the neighbour's photo out. The link is carried on, but the
/// neighbour still shows the hold that was there before: nothing passes between the two.
/// </summary>
public sealed class LinkedHoldsAfterAChangeTests
{
    [Theory]
    [InlineData(CarryKind.Changed, false)]
    [InlineData(CarryKind.Carried, true)]
    public async Task AfterThePromote_AndAfterALaterSync_OnlyAnUnchangedHoldHasTheOldValues(CarryKind kind, bool shares)
    {
        using var h = new WallTestHarness();
        var (centre, _) = await PromoteAsync(h, kind);

        Assert.Equal(shares, (await GetAsync(h, centre)).PullDx is not null);

        await SyncAsync(h);

        var hold = await GetAsync(h, centre);
        Assert.Equal((shares, shares), (hold.PullDx is not null, hold.SqueezeDx is not null));
    }

    [Theory]
    [InlineData(CarryKind.Changed, true)]
    [InlineData(CarryKind.Changed, false)]
    [InlineData(CarryKind.Carried, true)]
    [InlineData(CarryKind.Carried, false)]
    public async Task AnEdit_PassesOnlyBetweenHoldsThatAreTheSameStill(CarryKind kind, bool editTheCentre)
    {
        using var h = new WallTestHarness();
        var (centre, neighbour) = await PromoteAsync(h, kind);
        var (edited, other) = editTheCentre ? (centre, neighbour) : (neighbour, centre);

        await h.WallService.UpdateHoldAsync(edited, new HoldEdit { X = 0, Y = 0, Radius = 0, KeepGeometry = true, Color = FieldUpdate<string?>.Set("green") });

        Assert.Equal(kind == CarryKind.Carried, (await GetAsync(h, other)).Color == "green");
    }

    [Fact]
    public async Task ThePromote_WritesNothingOnThePanelItLeftOut_ALaterSyncDoes()
    {
        using var h = new WallTestHarness();
        var (centre, neighbour) = await PromoteAsync(h, CarryKind.Carried);

        Assert.Equal("Big", (await GetAsync(h, centre)).Name);
        Assert.Null((await GetAsync(h, neighbour)).Name);

        await SyncAsync(h);

        Assert.Equal("Big", (await GetAsync(h, neighbour)).Name);
    }

    [Fact]
    public async Task AChange_IsRemembered_WhenALaterUpdateCarriesTheHoldOn()
    {
        using var h = new WallTestHarness();
        var (centre, neighbour) = await PromoteAsync(h, CarryKind.Changed);
        Guid later;
        await using (var db = h.CreateContext())
        {
            var panel = new WallPanel { WallId = h.WallId, Col = 0, Row = 0, Generation = 2, Photo = [5], PhotoContentType = "image/jpeg" };
            var hold = new Hold { WallId = h.WallId, WallPanelId = panel.Id, X = 0.3, Y = 0.3, Radius = 0.02, Generation = 2 };
            db.AddRange(panel, hold);
            db.HoldLinks.Add(new HoldLink { WallId = h.WallId, HoldAId = hold.Id, HoldBId = neighbour });
            db.HoldGenerationLinks.Add(new HoldGenerationLink { WallId = h.WallId, OldHoldId = centre, NewHoldId = hold.Id, FromGeneration = 1, ToGeneration = 2 });
            await db.SaveChangesAsync();
            await db.Walls.Where(w => w.Id == h.WallId).ExecuteUpdateAsync(s => s.SetProperty(w => w.CurrentGeneration, 2));
            later = hold.Id;
        }

        await SyncAsync(h);

        Assert.Null((await GetAsync(h, later)).PullDx);
    }

    [Fact]
    public async Task AnOwnerWithoutAMemberRow_StillEditsALinkedHold()
    {
        using var h = new WallTestHarness();
        var (centre, neighbour) = await PromoteAsync(h, CarryKind.Carried);
        await using (var db = h.CreateContext())
        {
            await db.WallMembers.IgnoreQueryFilters().Where(m => m.WallId == h.WallId).ExecuteDeleteAsync();
        }

        await h.WallService.UpdateHoldAsync(centre, new HoldEdit { X = 0, Y = 0, Radius = 0, KeepGeometry = true, Color = FieldUpdate<string?>.Set("green") });

        Assert.Equal("green", (await GetAsync(h, neighbour)).Color);
    }

    /// <summary>A linked pair with a pull and a squeeze; the centre is re-shot, its hold carried as <paramref name="kind"/>.</summary>
    private static async Task<(Guid Centre, Guid Neighbour)> PromoteAsync(WallTestHarness h, CarryKind kind)
    {
        await h.SeedWallAsync(holdCount: 0);
        WallPanel old = new() { WallId = h.WallId, Col = 0, Row = 0, Generation = 0, Photo = [1], PhotoContentType = "image/jpeg" };
        WallPanel side = new() { WallId = h.WallId, Col = 1, Row = 0, Generation = 0, Photo = [2], PhotoContentType = "image/jpeg" };
        WallPanel staged = new() { WallId = h.WallId, Col = 0, Row = 0, Generation = 1, StagedPhoto = [3], StagedPhotoContentType = "image/jpeg" };
        var (before, neighbour) = (Mounted(h, old), Mounted(h, side));
        before.Name = "Big";
        Hold found = new() { WallId = h.WallId, WallPanelId = staged.Id, X = 0.3, Y = 0.3, Radius = 0.02, Generation = 1, IsAutoDetected = true };
        await using (var db = h.CreateContext())
        {
            db.AddRange(old, side, staged, before, neighbour, found);
            db.HoldLinks.Add(new HoldLink { WallId = h.WallId, HoldAId = before.Id, HoldBId = neighbour.Id });
            await db.SaveChangesAsync();
        }

        var update = new WallBigUpdateService(
            h.DbContextFactory, h.CurrentUser, h.HoldDetection, Substitute.For<IHoldOverlapMatcher>(), NullLogger<WallBigUpdateService>.Instance);
        await update.PromoteAsync(h.WallId, new BigUpdateConfirmation([new CarryoverDecision(before.Id, kind, found.Id)], [], [], []));
        await using var check = h.CreateContext();
        var link = await check.HoldLinks.SingleAsync(l => l.WallId == h.WallId);
        Assert.Equal(new HashSet<Guid> { found.Id, neighbour.Id }, new HashSet<Guid> { link.HoldAId, link.HoldBId });
        return (found.Id, neighbour.Id);
    }

    private static Hold Mounted(WallTestHarness h, WallPanel panel) => new()
    {
        WallId = h.WallId, WallPanelId = panel.Id, X = 0.3, Y = 0.3, Radius = 0.02, Generation = 0, PullDx = 0, PullDy = 0.03, SqueezeDx = 0.02, SqueezeDy = 0,
    };

    private static async Task SyncAsync(WallTestHarness h)
    {
        await using var db = h.CreateContext();
        await LinkedHoldSync.ReconcileAsync(db, h.WallId);
        await db.SaveChangesAsync();
    }

    private static async Task<Hold> GetAsync(WallTestHarness h, Guid id)
    {
        await using var db = h.CreateContext();
        return await db.Holds.AsNoTracking().SingleAsync(x => x.Id == id);
    }
}
