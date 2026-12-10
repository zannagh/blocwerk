// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Assets.DataDocs;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Blocwerk.Web.Controllers;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests;

/// <summary>
/// A hold's pull direction (<see cref="Hold.PullDx"/>, <see cref="Hold.PullDy"/>): written by the web editor's edit,
/// kept when an edit leaves it out (the app's panel editor never sends it), cleared by a "changed" mark, counted in the
/// hold's revision, and read by the holds document and the app's panel hold read.
/// </summary>
public class HoldPullDirectionTests
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    [Fact]
    public async Task AnEdit_SetsThePull_CountsTheRevision_AndAnEditWithoutItKeepsIt()
    {
        using var h = new WallTestHarness();
        var hold = (await h.SeedWallAsync(holdCount: 1))[0];
        var revision = (await ReadAsync(h, hold.Id)).Revision;

        await h.WallService.UpdateHoldAsync(hold.Id, Edit(hold) with { Pull = Down() });
        var set = await ReadAsync(h, hold.Id);
        Assert.Equal((0.0, 0.04), (set.PullDx, set.PullDy));
        Assert.Equal(revision + 1, set.Revision);

        await h.WallService.UpdateHoldAsync(hold.Id, Edit(hold) with { Color = "blue" });
        Assert.Equal((0.0, 0.04), ((await ReadAsync(h, hold.Id)).PullDx, (await ReadAsync(h, hold.Id)).PullDy));
    }

    [Fact]
    public async Task AnExplicitNull_ClearsThePull()
    {
        using var h = new WallTestHarness();
        var hold = (await h.SeedWallAsync(holdCount: 1))[0];
        await h.WallService.UpdateHoldAsync(hold.Id, Edit(hold) with { Pull = Down() });

        await h.WallService.UpdateHoldAsync(hold.Id, Edit(hold) with { Pull = FieldUpdate<ShapePoint?>.Set(null) });

        var after = await ReadAsync(h, hold.Id);
        Assert.Null(after.PullDx);
        Assert.Null(after.PullDy);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(double.NaN, 0.01)]
    [InlineData(3, 0)]
    public void AVectorWithoutADirection_OrOffThePhoto_IsRefused_AndThePullStays(double dx, double dy)
    {
        var hold = new Hold { PullDx = 0, PullDy = 0.02 };

        Assert.Throws<ArgumentException>(() => hold.SetPull(new ShapePoint { Dx = dx, Dy = dy }));

        Assert.Equal((0.0, 0.02), (hold.PullDx, hold.PullDy));
    }

    [Fact]
    public async Task MarkingTheHoldChanged_ClearsThePull()
    {
        using var h = new WallTestHarness();
        var hold = (await h.SeedWallAsync(holdCount: 1))[0];
        await h.WallService.UpdateHoldAsync(hold.Id, Edit(hold) with { Pull = Down() });

        await h.WallService.MarkHoldModifiedAsync(hold.Id);

        Assert.Null((await ReadAsync(h, hold.Id)).GetPull());
    }

    [Fact]
    public void AClone_CarriesThePull()
    {
        var hold = new Hold { PullDx = -0.01, PullDy = 0.03 };

        var clone = hold.Clone();

        Assert.Equal((-0.01, 0.03), (clone.PullDx, clone.PullDy));
    }

    [Fact]
    public async Task TheHoldsDocument_CarriesThePull_AndLeavesItOutWithoutOne()
    {
        using var h = new WallTestHarness();
        var holds = await h.SeedWallAsync(holdCount: 2);
        await h.WallService.UpdateHoldAsync(holds[0].Id, Edit(holds[0]) with { Pull = Down() });

        await using var db = h.CreateContext();
        var document = await HoldsDocumentBuilder.BuildAsync(db, h.WallId, default);

        Assert.NotNull(document);
        var pulled = Assert.Single(document.Holds, d => d.Id == holds[0].Id);
        Assert.Equal(new Blocwerk.Contracts.Documents.DocumentPoint(0, 0.04), pulled.Pull);
        Assert.Null(Assert.Single(document.Holds, d => d.Id == holds[1].Id).Pull);
        Assert.DoesNotContain("\"pull\"", JsonSerializer.Serialize(
            document.Holds.Single(d => d.Id == holds[1].Id), Blocwerk.Contracts.Documents.DataDocumentSchema.Options));
    }

    [Theory]
    [InlineData("""{ "id": "00000000-0000-0000-0000-000000000001", "x": 0.5, "y": 0.5, "radius": 0.02, "category": "Hand" }""")]
    [InlineData("""{ "id": "00000000-0000-0000-0000-000000000001", "keepAbsent": true, "color": null }""")]
    public void TheAppsPanelUpdate_KeepsThePull_InBothReadings(string json)
    {
        var update = JsonSerializer.Deserialize<DevicePanelHoldUpdate>(json, Web)!;

        Assert.False(update.ToEdit(new Dictionary<Guid, Guid>()).Pull.HasValue);
    }

    [Fact]
    public void TheAppsPanelRead_ShowsThePull()
    {
        var hold = new Hold { X = 0.5, Y = 0.5, PullDx = 0.02, PullDy = 0 };

        var read = DevicePanelHold.From(hold);

        Assert.Equal((0.02, 0.0), (read.Pull!.Dx, read.Pull.Dy));
        Assert.Null(DevicePanelHold.From(new Hold()).Pull);
    }

    private static FieldUpdate<ShapePoint?> Down() => FieldUpdate<ShapePoint?>.Set(new ShapePoint { Dx = 0, Dy = 0.04 });

    private static HoldEdit Edit(Hold hold) => new() { X = hold.X, Y = hold.Y, Radius = hold.Radius };

    private static async Task<Hold> ReadAsync(WallTestHarness h, Guid id)
    {
        await using var db = h.CreateContext();
        return await db.Holds.AsNoTracking().SingleAsync(x => x.Id == id);
    }
}
