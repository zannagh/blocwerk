// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.WallUndo;

/// <summary>An editor that was open while the wall changed cannot save a boulder with replaced holds.</summary>
public class WallUndoOpenEditorTests
{
    [Fact]
    public async Task ReviseWithAnUndoneHold_IsRefused_AndNothingChanges()
    {
        using var s = await UndoScenario.UpdatedAsync();
        await s.UndoAsync();
        var held = await s.HoldsOfAsync(s.Plain);

        await RefusedAsync(() => s.H.BoulderService.ReviseBoulderAsync(s.Plain, [new(s.TwinId)], name: "Late"));

        Assert.Equal(held.Order(), (await s.HoldsOfAsync(s.Plain)).Order());
        Assert.Equal("Plain", (await s.BoulderAsync(s.Plain)).Name);
    }

    [Fact]
    public async Task CreateWithAnUndoneHold_IsRefused()
    {
        using var s = await UndoScenario.UpdatedAsync();
        await s.UndoAsync();

        await RefusedAsync(() => s.H.BoulderService.CreateBoulderAsync(s.WallId, "Late", null, [new(s.NewHoldId)]));

        await using var db = s.H.CreateContext();
        Assert.False(await db.Boulders.AnyAsync(b => b.Name == "Late"));
    }

    [Fact]
    public async Task AHistoricBoulderIsNotRevivedOnItsUndoneHolds()
    {
        using var s = await UndoScenario.UpdatedAsync();
        var stays = await s.AddBoulderAsync("Stays", s.NewHoldId);
        await s.UndoAsync();

        await RefusedAsync(() => s.H.BoulderService.ReviseBoulderAsync(stays, [new(s.NewHoldId)]));

        Assert.True((await s.BoulderAsync(stays)).IsHistoric);
    }

    [Fact]
    public async Task ADraftOnUndoneHolds_IsNotPublished()
    {
        using var s = await UndoScenario.UpdatedAsync();
        var id = await s.AddBoulderAsync("Draft", s.NewHoldId);
        await s.EditAsync(async db => (await db.Boulders.SingleAsync(b => b.Id == id)).IsDraft = true);
        await s.UndoAsync();

        await RefusedAsync(() => s.H.BoulderService.PublishBoulderAsync(id));

        Assert.True((await s.BoulderAsync(id)).IsDraft);
    }

    [Fact]
    public async Task ReviseWithHoldsANormalUpdateReplaced_IsRefusedToo()
    {
        using var s = await UndoScenario.UpdatedAsync();
        await RefusedAsync(() => s.H.BoulderService.ReviseBoulderAsync(s.Plain, [new(s.Old[0])]));
    }

    [Fact]
    public async Task CurrentHolds_AlsoOnAPanelTheUpdateSkipped_AreAccepted()
    {
        using var s = await UndoScenario.UpdatedAsync();
        await s.UndoAsync();
        var two = await s.CopyOfAsync(2);

        await s.H.BoulderService.ReviseBoulderAsync(s.Plain, [new(two), new(s.Old[3])]);

        Assert.Equal(new[] { two, s.Old[3] }.Order(), (await s.HoldsOfAsync(s.Plain)).Order());
    }

    private static async Task RefusedAsync(Func<Task<Boulder>> save)
    {
        var ex = await Assert.ThrowsAsync<UserFacingException>(save);
        Assert.Equal(BoulderService.WallChangedMessage, ex.Message);
    }
}
