// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.Tests.Automation;
using Blocwerk.Web.Controllers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using static Blocwerk.Core.Tests.VirtualHoldKit;

namespace Blocwerk.Core.Tests;

/// <summary><c>/api/v1/walls/{w}/holds</c>: make a virtual hold actual, and join two virtual holds.</summary>
public sealed class VirtualHoldRoutesTests
{
    [Theory]
    [InlineData(null)]
    [InlineData(WallRole.Admin)]
    [InlineData(WallRole.Moderator)]
    public async Task MakeActual_AsItIs_KeepsThePlace_AndAResendIsDone(WallRole? role)
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        var id = await AddVirtualAsync(f);
        if (role is { } r)
        {
            f.Harness.ActingUser = await f.Harness.AddMemberAsync($"{r}@test", r);
        }

        var first = await HoldsApi(f).MakeActual(f.Harness.WallId, id, null, default);
        var again = await HoldsApi(f).MakeActual(f.Harness.WallId, id, Body<DeviceMakeActualRequest>("{}"), default);

        Assert.Equal(id, Answer<DeviceVirtualHoldResult>(first).HoldId);
        Assert.Equal(id, Answer<DeviceVirtualHoldResult>(again).HoldId);
        var hold = await FindAsync(f.Harness, id);
        Assert.Equal((false, 0.3), (hold!.IsVirtual, hold.X));
        var batch = Assert.Single(await AutomationApiFixture.ApiBatchesAsync(f.Harness));
        Assert.StartsWith($"{ApiWriteAudit.LabelPrefix}{DeviceVirtualHoldsController.MakeActualAction} key:", batch.Label);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MakeActual_OntoADetectedHold_TakesItsPlace_AndAResendIsDone(bool legacyCentre)
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        var id = await AddVirtualAsync(f, change: h => h.WallPanelId = legacyCentre ? null : f.PanelId);
        await using (var db = f.Harness.CreateContext())
        {
            db.BoulderHolds.Add(new BoulderHold { BoulderId = f.BoulderId, HoldId = id });
            await db.SaveChangesAsync();
        }

        var body = Body<DeviceMakeActualRequest>($$"""{"detectedHoldId":"{{f.Centre.Id}}"}""");
        var first = await HoldsApi(f).MakeActual(f.Harness.WallId, id, body, default);
        var again = await HoldsApi(f).MakeActual(f.Harness.WallId, id, body, default);

        Assert.Equal(id, Answer<DeviceVirtualHoldResult>(first).HoldId);
        Assert.Equal(id, Answer<DeviceVirtualHoldResult>(again).HoldId);
        var hold = await FindAsync(f.Harness, id);
        Assert.Equal((false, f.Centre.X, f.Centre.Y), (hold!.IsVirtual, hold.X, hold.Y));
        Assert.Null(await FindAsync(f.Harness, f.Centre.Id));
        await using var check = f.Harness.CreateContext();
        Assert.True(await check.BoulderHolds.AnyAsync(b => b.BoulderId == f.BoulderId && b.HoldId == id));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MakeActual_RefusesADetectedHoldOnAnotherPhoto(bool legacyCentre)
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        var id = await AddVirtualAsync(f, change: h => h.WallPanelId = legacyCentre ? null : f.PanelId);
        await using var db = f.Harness.CreateContext();
        var neighbour = await db.Holds.SingleAsync(h => h.WallPanelId != null && h.WallPanelId != f.PanelId);

        var body = new DeviceMakeActualRequest { DetectedHoldId = neighbour.Id };
        var result = await HoldsApi(f).MakeActual(f.Harness.WallId, id, body, default);

        Refused(result, 400, "These holds are on different photos, so they cannot be merged.");
        Assert.True((await FindAsync(f.Harness, id))!.IsVirtual);
        Assert.NotNull(await FindAsync(f.Harness, neighbour.Id));
    }

    [Theory]
    [InlineData("none", 1)]
    [InlineData("another", 2)]
    [InlineData("same", 1)]
    public async Task MakeActual_OntoAHoldAnUpdateCarriedOver_KeepsWhereItCameFrom(string ownPredecessor, int links)
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        var id = await AddVirtualAsync(f);
        var before = await AddVirtualAsync(f, change: h => (h.WallPanelId, h.Generation) = (null, -1));
        var another = await AddVirtualAsync(f, 0.4, h => (h.WallPanelId, h.Generation) = (null, -1));
        await using (var db = f.Harness.CreateContext())
        {
            db.HoldGenerationLinks.Add(Carried(before, f.Centre.Id));
            if (ownPredecessor != "none")
            {
                db.HoldGenerationLinks.Add(Carried(ownPredecessor == "same" ? before : another, id));
            }

            await db.SaveChangesAsync();
        }

        var answer = await HoldsApi(f).MakeActual(f.Harness.WallId, id, new DeviceMakeActualRequest { DetectedHoldId = f.Centre.Id }, default);

        Assert.Equal(id, Answer<DeviceVirtualHoldResult>(answer).HoldId);
        Assert.Null(await FindAsync(f.Harness, f.Centre.Id));
        await using var check = f.Harness.CreateContext();
        var left = await check.HoldGenerationLinks.AsNoTracking().ToListAsync();
        Assert.Equal(links, left.Count);
        Assert.All(left, l => Assert.Equal(id, l.NewHoldId));
        Assert.Contains(left, l => l.OldHoldId == before);

        HoldGenerationLink Carried(Guid from, Guid to) => new()
        {
            WallId = f.Harness.WallId, OldHoldId = from, NewHoldId = to, FromGeneration = -1, ToGeneration = 0,
        };
    }

    [Fact]
    public async Task Join_KeepsTheFirst_AndAResendIsDone()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        var (first, second) = (await AddVirtualAsync(f), await AddVirtualAsync(f, 0.4));
        var body = Body<DeviceHoldPairRequest>($$"""{"firstId":"{{first}}","secondId":"{{second}}"}""");

        var done = await HoldsApi(f).Join(f.Harness.WallId, body, default);
        var again = await HoldsApi(f).Join(f.Harness.WallId, body, default);

        Assert.Equal(first, Answer<DeviceVirtualHoldResult>(done).HoldId);
        Assert.Equal(first, Answer<DeviceVirtualHoldResult>(again).HoldId);
        Assert.True((await FindAsync(f.Harness, first))!.IsVirtual);
        Assert.Null(await FindAsync(f.Harness, second));
        Assert.Single(await AutomationApiFixture.ApiBatchesAsync(f.Harness));
    }

    [Theory]
    [InlineData("wall")]
    [InlineData("older")]
    [InlineData("staged")]
    public async Task AHoldThatIsNoLiveHoldOfThisWall_Is400_InEveryPlace(string which)
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        var mine = await AddVirtualAsync(f);
        var other = await NotLiveAsync(f, which);
        var api = HoldsApi(f);
        var wall = f.Harness.WallId;
        const string message = DeviceVirtualHoldsController.NotThisWalls;

        Refused(await api.MakeActual(wall, other, null, default), 400, message);
        Refused(await api.MakeActual(wall, mine, new DeviceMakeActualRequest { DetectedHoldId = other }, default), 400, message);
        Refused(await api.Join(wall, new DeviceHoldPairRequest { FirstId = other, SecondId = mine }, default), 400, message);
        Refused(await api.Join(wall, new DeviceHoldPairRequest { FirstId = mine, SecondId = other }, default), 400, message);
        Assert.True((await FindAsync(f.Harness, other))!.IsVirtual);
        Assert.True((await FindAsync(f.Harness, mine))!.IsVirtual);
    }

    [Fact]
    public async Task WhatTheToolsRefuse_Is400_WithTheReason()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        var (virtualId, second) = (await AddVirtualAsync(f), await AddVirtualAsync(f, 0.4));
        var api = HoldsApi(f);
        var wall = f.Harness.WallId;

        Refused(await api.MakeActual(wall, f.Centre.Id, new DeviceMakeActualRequest { DetectedHoldId = f.Edge.Id }, default), 400, "Selected hold is not virtual.");
        Refused(await api.MakeActual(wall, virtualId, new DeviceMakeActualRequest { DetectedHoldId = virtualId }, default), 400, "A hold cannot be merged into itself.");
        Refused(await api.MakeActual(wall, virtualId, new DeviceMakeActualRequest { DetectedHoldId = second }, default), 400, DeviceVirtualHoldsController.DetectedIsVirtual);
        Refused(await api.MakeActual(wall, virtualId, new DeviceMakeActualRequest { DetectedHoldId = Guid.NewGuid() }, default), 400, DeviceVirtualHoldsController.NotThisWalls);
        Refused(await api.Join(wall, new DeviceHoldPairRequest { FirstId = virtualId, SecondId = f.Centre.Id }, default), 400, "Both holds must be virtual.");
        Refused(await api.Join(wall, new DeviceHoldPairRequest { FirstId = virtualId, SecondId = virtualId }, default), 400, "A hold cannot be merged into itself.");
        Refused(await api.Join(wall, Body<DeviceHoldPairRequest>("{}"), default), 400, DeviceVirtualHoldsController.JoinShape);
        using (WallHoldWriteLock.TryAcquire(wall, "test"))
        {
            var busy = await api.Join(wall, new DeviceHoldPairRequest { FirstId = virtualId, SecondId = second }, default);
            Assert.Contains("Try again", Answer<ApiErrorResponse>(busy, 400).Message);
        }

        Assert.NotNull(await FindAsync(f.Harness, second));
        Assert.Empty(await AutomationApiFixture.ApiBatchesAsync(f.Harness));
    }

    [Theory]
    [InlineData(WallRole.Member, 403)]
    [InlineData(WallRole.Guest, 403)]
    [InlineData(null, 404)]
    public async Task WhoMayNotEditHolds_IsRefused(WallRole? role, int status)
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        var (first, second) = (await AddVirtualAsync(f), await AddVirtualAsync(f, 0.4));
        f.Harness.ActingUser = role is { } r ? await f.Harness.AddMemberAsync($"{r}@test", r) : await OutsiderAsync(f.Harness);

        var actual = await HoldsApi(f).MakeActual(f.Harness.WallId, first, null, default);
        var join = await HoldsApi(f).Join(f.Harness.WallId, new DeviceHoldPairRequest { FirstId = first, SecondId = second }, default);

        foreach (var result in new[] { actual, join })
        {
            if (status == 404)
            {
                Assert.IsType<NotFoundResult>(result);
            }
            else
            {
                Refused(result, status, DeviceVirtualHoldsController.EditorsOnly);
            }
        }

        Assert.True((await FindAsync(f.Harness, first))!.IsVirtual);
        Assert.NotNull(await FindAsync(f.Harness, second));
    }

    /// <summary>A virtual hold the wall does not show: another wall's, an older photo's, or a staged one.</summary>
    private static async Task<Guid> NotLiveAsync(PanelCropFixture f, string which)
    {
        if (which == "wall")
        {
            var wallId = await AddWallAsync(f.Harness);
            return await AddVirtualAsync(f, change: h => (h.WallId, h.WallPanelId) = (wallId, null));
        }

        if (which == "older")
        {
            return await AddVirtualAsync(f, change: h => (h.WallPanelId, h.Generation) = (null, -1));
        }

        var staged = new WallPanel { WallId = f.Harness.WallId, Col = 0, Row = 0, Generation = 1, StagedPhoto = [1] };
        await using (var db = f.Harness.CreateContext())
        {
            db.WallPanels.Add(staged);
            await db.SaveChangesAsync();
        }

        return await AddVirtualAsync(f, change: h => (h.WallPanelId, h.Generation) = (staged.Id, 1));
    }
}
