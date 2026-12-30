// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;

namespace Blocwerk.Core.Tests.EditorCopies;

/// <summary>
/// The starting outline of a picked round hold is no change, also after the page has rendered again: a later save does not
/// write it over what another tab stored, and Discard does not keep it.
/// </summary>
public class StaleEditorRoundPickTests
{
    [Fact]
    public async Task RenderedAgainWhilePicked_ThenRenamed_TheOtherTabsOutlineStays()
    {
        using var harness = new WallTestHarness();
        var shown = (await harness.SeedWallAsync(1))[0].Clone();
        var editor = StaleEditor.Open(harness.WallService, [shown]);
        PickRoundThenRenderAgain(editor, shown);
        var others = ShapePoint.DefaultOctagon(0.05);
        await harness.WallService.UpdateHoldAsync(
            shown.Id, new HoldEdit { X = 0, Y = 0, Radius = 0, KeepGeometry = true, ShapePoints = others });

        StaleEditor.Call(editor, "SetHoldName", shown, "Renamed");
        await StaleEditor.Save(editor);

        var stored = await StaleEditor.StoredAsync(harness, shown.Id);
        Assert.Equal("Renamed", stored.Name);
        Assert.Equal(others[0].Dx, stored.ShapePoints?[0].Dx);
    }

    [Fact]
    public async Task RenderedAgainWhilePicked_DiscardLeavesItRound()
    {
        using var harness = new WallTestHarness();
        var shown = (await harness.SeedWallAsync(1))[0].Clone();
        var editor = StaleEditor.Open(harness.WallService, [shown]);
        PickRoundThenRenderAgain(editor, shown);

        StaleEditor.Call(editor, "DiscardChanges");

        Assert.Null(Assert.Single(editor.Holds).ShapePoints);
    }

    private static void PickRoundThenRenderAgain(Web.Components.Shared.WallPhotoEditor editor, Hold hold)
    {
        Assert.Null(hold.ShapePoints);
        StaleEditor.Call(editor, "BeginShapeEdit", hold);
        StaleEditor.Call(editor, "OnParametersSet");
    }
}
