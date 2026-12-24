// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Web.Controllers;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests;

/// <summary>What the panel's holds say about the last wall update, by the rules of the web editor's highlight.</summary>
public sealed class DevicePanelHoldChangeTests
{
    [Fact]
    public async Task AMovedHold_AndANewOne_AreTold_WithALine()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        await CarryCentreAsync(f, HoldMoveOutcome.Kept, h => h.NeedsReview = true);

        var changes = await ReadAsync(f);

        Assert.Equal(new DevicePanelHoldChange("Moved", "Moved 6 cm"), changes[f.Centre.Id]);
        Assert.Equal(new DevicePanelHoldChange("New", "New since the last update"), changes[f.Edge.Id]);
    }

    [Fact]
    public async Task AHoldTheUpdateDidNotFind_IsTold_UntilSomebodyEditsIt()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        await CarryCentreAsync(f, HoldMoveOutcome.Stayed, h => h.KeptUnconfirmedGeneration = 1);
        Assert.Equal(new DevicePanelHoldChange("NotFound", "Not found by the last update"), (await ReadAsync(f))[f.Centre.Id]);

        var batch = new DevicePanelHoldBatchRequest
        {
            Updated = [new DevicePanelHoldUpdate { Id = f.Centre.Id, X = 0.55, Y = 0.5, Radius = 0.03 }],
        };
        var saved = DevicePanelHoldsControllerTests.Value<DevicePanelHoldBatchResponse>(
            await DevicePanelHoldsControllerTests.Controller(f).Save(f.Harness.WallId, f.PanelId, batch, default), 200);

        // The answer to a save says it like the list does: the edited hold is settled, the other one is still new.
        Assert.Null(saved.Holds.Single(h => h.Id == f.Centre.Id).Change);
        Assert.Equal("New", saved.Holds.Single(h => h.Id == f.Edge.Id).Change?.Kind);
    }

    [Fact]
    public async Task OnAPanelWithoutAnUpdate_NothingIsNew_AndAMarkedHoldIsChanged()
    {
        using var f = new PanelCropFixture();
        await f.SeedAsync();
        await EditAsync(f, h => h.NeedsReview = true);

        var changes = await ReadAsync(f);

        Assert.Equal(new DevicePanelHoldChange("Changed", "Marked as changed"), changes[f.Centre.Id]);
        Assert.Null(changes[f.Edge.Id]);
    }

    private static async Task<Dictionary<Guid, DevicePanelHoldChange?>> ReadAsync(PanelCropFixture f)
    {
        var api = DevicePanelHoldsControllerTests.Controller(f);
        var holds = DevicePanelHoldsControllerTests.Ok(await api.List(f.Harness.WallId, f.PanelId, default));
        return holds.ToDictionary(h => h.Id, h => h.Change);
    }

    /// <summary>The centre hold continues an earlier one, measured 6 cm away; the edge hold has no predecessor.</summary>
    private static async Task CarryCentreAsync(PanelCropFixture f, HoldMoveOutcome outcome, Action<Hold> edit)
    {
        await EditAsync(f, edit);
        await using var db = f.Harness.CreateContext();
        db.HoldGenerationLinks.Add(new HoldGenerationLink
        {
            WallId = f.Harness.WallId, NewHoldId = f.Centre.Id, FromGeneration = 0, ToGeneration = 1, MoveDistanceMm = 60, MoveOutcome = outcome,
        });
        await db.SaveChangesAsync();
    }

    private static async Task EditAsync(PanelCropFixture f, Action<Hold> edit)
    {
        await using var db = f.Harness.CreateContext();
        edit(await db.Holds.SingleAsync(h => h.Id == f.Centre.Id));
        await db.SaveChangesAsync();
    }
}
