// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Reflection;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace Blocwerk.Core.Tests.EditorCopies;

/// <summary>
/// A wall editor that was opened before somebody else changed a hold: its Save writes what was changed in it, and leaves
/// the rest of the hold as the other one saved it.
/// </summary>
public class StaleEditorSaveTests
{
    private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

    [Fact]
    public async Task WhatWasNotChangedInAnOldTab_StaysAsSavedMeanwhile()
    {
        using var harness = new WallTestHarness();
        var seeded = (await harness.SeedWallAsync(1))[0];
        var oldTab = new List<Hold> { seeded.Clone() };
        await harness.WallService.UpdateHoldAsync(seeded.Id, new HoldEdit
        {
            X = 0.7,
            Y = seeded.Y,
            Radius = seeded.Radius,
            Color = FieldUpdate<string?>.Set("green"),
            Material = FieldUpdate<HoldMaterial?>.Set(HoldMaterial.Wood),
            HandType = FieldUpdate<HoldHandType?>.Set(Enum.GetValues<HoldHandType>()[0]),
            Pull = FieldUpdate<ShapePoint?>.Set(new ShapePoint { Dx = 0, Dy = 0.04 }),
            Squeeze = FieldUpdate<ShapePoint?>.Set(new ShapePoint { Dx = 0.04, Dy = 0 }),
        });

        var editor = Editor(harness, oldTab);
        Call(editor, "ToggleKickboard", oldTab[0]);
        await Save(editor);

        var stored = await Stored(harness, seeded.Id);
        Assert.True(stored.IsOnKickboard);
        Assert.Equal((0.04, 0.04), (stored.PullDy, stored.SqueezeDx));
        Assert.Equal(("green", HoldMaterial.Wood, 0.7), (stored.Color, stored.Material, stored.X));
        Assert.NotNull(stored.HandType);
    }

    [Fact]
    public async Task ASuggestedColourThatIsConfirmed_IsSaved_AlthoughTheColourIsTheSame()
    {
        using var harness = new WallTestHarness();
        var seeded = (await harness.SeedWallAsync(1))[0];
        await using (var db = harness.DbContextFactory.CreateDbContext())
        {
            db.CurrentUserId = harness.Owner.Id;
            var hold = await db.Holds.SingleAsync(h => h.Id == seeded.Id);
            (hold.Color, hold.ProposedColor) = ("red", "red");
            await db.SaveChangesAsync();
        }

        var holds = new List<Hold> { await Stored(harness, seeded.Id) };
        var editor = Editor(harness, holds);
        Call(editor, "ConfirmProposedColor", holds[0]);
        await Save(editor);

        Assert.Null((await Stored(harness, seeded.Id)).ProposedColor);
    }

    private static WallPhotoEditor Editor(WallTestHarness harness, List<Hold> holds)
    {
        var saver = new HoldBatchSaver(harness.WallService, _ => throw new InvalidOperationException(), NullLogger.Instance);

        // Set directly because there is no renderer here to pass parameters (BL0005 is about real renders).
#pragma warning disable BL0005
        return new WallPhotoEditor
        {
            Holds = holds,
            OnBatchSave = new EventCallback<WallPhotoEditor.BatchChanges>(null, (Func<WallPhotoEditor.BatchChanges, Task>)(c => saver.SaveAsync(c))),
        };
#pragma warning restore BL0005
    }

    private static void Call(WallPhotoEditor editor, string method, Hold hold) =>
        typeof(WallPhotoEditor).GetMethod(method, Private)!.Invoke(editor, [hold]);

    private static Task Save(WallPhotoEditor editor) =>
        (Task<bool>)typeof(WallPhotoEditor).GetMethod("SaveBatchAsync", Private)!.Invoke(editor, [true])!;

    private static async Task<Hold> Stored(WallTestHarness harness, Guid id)
    {
        await using var db = harness.DbContextFactory.CreateDbContext();
        db.CurrentUserId = harness.Owner.Id;
        return await db.Holds.AsNoTracking().SingleAsync(h => h.Id == id);
    }
}
