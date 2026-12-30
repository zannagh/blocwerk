// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Tests.EditorCopies;

/// <summary>
/// A wall editor that was opened before somebody else changed a hold: its Save writes what was changed in it, and leaves
/// the rest of the hold as the other one saved it.
/// </summary>
public class StaleEditorSaveTests
{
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

        var editor = StaleEditor.Open(harness.WallService, oldTab);
        StaleEditor.Call(editor, "ToggleKickboard", oldTab[0]);
        await StaleEditor.Save(editor);

        var stored = await StaleEditor.StoredAsync(harness, seeded.Id);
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

        var holds = new List<Hold> { await StaleEditor.StoredAsync(harness, seeded.Id) };
        var editor = StaleEditor.Open(harness.WallService, holds);
        await harness.WallService.UpdateHoldAsync(
            seeded.Id, new HoldEdit { X = 0, Y = 0, Radius = 0, KeepGeometry = true, Material = HoldMaterial.Wood });
        StaleEditor.Call(editor, "ConfirmProposedColor", holds[0]);
        await StaleEditor.Save(editor);

        // The material goes with it, as this editor shows it: wood set meanwhile does not take the colour.
        var stored = await StaleEditor.StoredAsync(harness, seeded.Id);
        Assert.Null(stored.ProposedColor);
        Assert.Equal((holds[0].Color, holds[0].Material), (stored.Color, stored.Material));
    }
}
