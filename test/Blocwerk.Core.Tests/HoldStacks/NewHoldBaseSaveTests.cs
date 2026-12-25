// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Reflection;
using Blocwerk.Core.Entities;
using Blocwerk.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.HoldStacks;

/// <summary>What a new hold was put on in the wall editor before its first save is what the save stores.</summary>
public class NewHoldBaseSaveTests
{
    private static readonly BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    [Fact]
    public async Task OnAHoldOfTheWall()
    {
        using var harness = new WallTestHarness();
        var holds = await harness.SeedWallAsync(2);
        var upper = NewHold(harness, 0.8, on: holds[0].Id);

        await SaveAsync(Editor(harness, holds, [upper], chosen: [upper]));

        Assert.Equal(holds[0].Id, await BaseAsync(harness, upper));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OnAnotherNewHold_WhicheverWasPlacedFirst(bool upperFirst)
    {
        using var harness = new WallTestHarness();
        var holds = await harness.SeedWallAsync(1);
        var lower = NewHold(harness, 0.6);
        var upper = NewHold(harness, 0.8, on: lower.Id);

        await SaveAsync(Editor(harness, holds, upperFirst ? [upper, lower] : [lower, upper], chosen: [upper]));

        Assert.Equal(lower.Id, await BaseAsync(harness, upper));
        Assert.Equal(lower.Id, upper.StackedOnHoldId);
        Assert.Null(await BaseAsync(harness, lower));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task OnTheWallItself_ThoughItLiesOnANewVolume(bool upperFirst)
    {
        using var harness = new WallTestHarness();
        var holds = await harness.SeedWallAsync(1);
        var volume = Volume(harness);
        var left = NewHold(harness, 0.6);
        var onIt = NewHold(harness, 0.62);

        await SaveAsync(Editor(harness, holds, upperFirst ? [left, onIt, volume] : [volume, left, onIt], chosen: [left]));

        Assert.Null(await BaseAsync(harness, left));
        Assert.Equal(volume.Id, await BaseAsync(harness, onIt)); // nobody chose: by its place, as before
    }

    [Fact]
    public async Task OnANewHoldThatCouldNotBeSaved_StaysToBeSaved_AndTheNextSaveStoresIt()
    {
        using var harness = new WallTestHarness();
        var holds = await harness.SeedWallAsync(1);
        var lower = NewHold(harness, 0.6);
        var upper = NewHold(harness, 0.8, on: lower.Id);
        var away = true;
        var editor = Editor(harness, holds, [upper, lower], chosen: [upper], fails: h => away && h.Id == lower.Id);

        await SaveAsync(editor);

        Assert.Equal([lower], editor.EditLists.Added);
        Assert.Equal([upper.Id], editor.EditLists.Updated);
        Assert.Null(await BaseAsync(harness, upper));
        var discarded = (List<Hold>)typeof(WallPhotoEditor).GetField("_snapshotHolds", Private)!.GetValue(editor)!;
        Assert.Null(discarded.Single(h => h.Id == upper.Id).StackedOnHoldId);

        away = false;
        await SaveAsync(editor);

        Assert.Equal(lower.Id, await BaseAsync(harness, upper));
        Assert.Empty(editor.EditLists.Added);
        Assert.Empty(editor.EditLists.Updated);
        Assert.Empty(editor.EditLists.Restacked);
    }

    [Fact]
    public async Task ANewHoldThatCouldNotBeSaved_KeepsItsNewBase()
    {
        using var harness = new WallTestHarness();
        var holds = await harness.SeedWallAsync(1);
        var lower = NewHold(harness, 0.6);
        var upper = NewHold(harness, 0.8, on: lower.Id);
        var away = true;
        var editor = Editor(harness, holds, [upper, lower], chosen: [upper], fails: h => away && h.Id == upper.Id);

        await SaveAsync(editor);
        away = false;
        await SaveAsync(editor);

        Assert.Equal(lower.Id, await BaseAsync(harness, upper));
    }

    private static Hold NewHold(WallTestHarness harness, double at, Guid? on = null) =>
        new() { WallId = harness.WallId, X = at, Y = at, Radius = 0.02, StackedOnHoldId = on };

    private static Hold Volume(WallTestHarness harness) =>
        new() { WallId = harness.WallId, X = 0.6, Y = 0.6, Radius = 0.12, ShapePoints = ShapePoint.DefaultOctagon(0.12) };

    private static WallPhotoEditor Editor(WallTestHarness harness, List<Hold> stored, Hold[] added, Hold[] chosen, Func<Hold, bool>? fails = null)
    {
        var saver = async (Hold h) => fails?.Invoke(h) == true
            ? throw new TimeoutException("The database is away.")
            : (await harness.WallService.AddHoldAsync(harness.WallId, h.X, h.Y, h.Radius, h.Color, shapePoints: h.ShapePoints)).Id;

        // Set directly because there is no renderer here to pass parameters (BL0005 is about real renders).
#pragma warning disable BL0005
        var editor = new WallPhotoEditor
        {
            Holds = [.. stored.Select(h => h.Clone()), .. added],
            OnBatchSave = new EventCallback<WallPhotoEditor.BatchChanges>(
                null, (WallPhotoEditor.BatchChanges changes) => new HoldBatchSaver(harness.WallService, saver, NullLogger.Instance).SaveAsync(changes)),
        };
#pragma warning restore BL0005
        editor.EditLists.Added.AddRange(added);
        editor.EditLists.Restacked.UnionWith(chosen.Select(h => h.Id));
        return editor;
    }

    private static Task SaveAsync(WallPhotoEditor editor) =>
        (Task)typeof(WallPhotoEditor).GetMethod("SaveBatchAsync", Private)!.Invoke(editor, [true])!;

    private static async Task<Guid?> BaseAsync(WallTestHarness harness, Hold hold)
    {
        await using var db = harness.CreateContext();
        return (await db.Holds.FindAsync(hold.Id))!.StackedOnHoldId;
    }
}
