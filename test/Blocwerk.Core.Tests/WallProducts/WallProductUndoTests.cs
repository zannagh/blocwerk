// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.WallUndo;
using Blocwerk.Web.Components.Shared;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.WallProducts;

/// <summary>Saving and undo see a hold's set name and mount.</summary>
public sealed class WallProductUndoTests
{
    [Fact]
    public void AWallUpdatesUndo_NoticesALaterChange_AndAHoldWithoutPrintsAsBefore()
    {
        var hold = new Hold { X = 0.3, Y = 0.4, Radius = 0.02 };
        var without = WallStateReader.Print(hold);

        hold.Mount = HoldMounts.Bolt;
        var mounted = WallStateReader.Print(hold);

        Assert.NotEqual(without, mounted);
        hold.Mount = null;
        Assert.Equal(without, WallStateReader.Print(hold));
    }

    [Fact]
    public async Task TheEditorsSave_WritesMemberAndMount()
    {
        using var s = await WallProductScene.CreateAsync();
        var hold = (await s.HoldAsync(s.Holds[0].Id)).Clone();
        (hold.SetMemberId, hold.Mount) = (WallProductScene.B, HoldMounts.Bolt);
        var saver = new HoldBatchSaver(s.H.WallService, _ => Task.FromResult(Guid.Empty), NullLogger.Instance);

        await saver.SaveAsync(new([], [hold], [], []));

        var stored = await s.HoldAsync(hold.Id);
        Assert.Equal((WallProductScene.B, HoldMounts.Bolt), (stored.SetMemberId, stored.Mount));
    }
}
