// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Web.Components.Shared;

namespace Blocwerk.Core.Tests.EditorCopies;

/// <summary>
/// The outline a picked round hold is offered to drag is not the hold's: not after its add has given it another id, not
/// with the Tilt tool, not across a save, and it never stands for an outline that was really stored.
/// </summary>
public class RoundHoldOutlineTests
{
    [Fact]
    public async Task ANewHoldPickedWhileItsAddRuns_StaysRound()
    {
        await using var page = await SlowSave.OpenAsync();
        var added = await page.AddAsync();
        await page.BeginAsync();
        await page.InvokeAsync("SetMode", HoldTouchupTool.Shape);
        await page.InvokeAsync("BeginShapeEdit", added);
        await page.EndAsync();

        await page.InvokeAsync("SetMode", HoldTouchupTool.Move);

        Assert.All(page.Editor.Holds.Where(h => h.Id == added.Id), h => Assert.Null(h.ShapePoints));
        Assert.False(page.Editor.HasUnsavedChanges);
    }

    [Fact]
    public async Task PickedWithTilt_ThenRenamed_NoOutlineIsSaved()
    {
        await using var editor = await HistoryEditor.PanelAsync();
        await editor.InvokeAsync("SetMode", HoldTouchupTool.ShapeTilt);
        await editor.InvokeAsync("BeginShapeTilt", Circle(editor));

        await editor.InvokeAsync("SetHoldName", Circle(editor), "Renamed");

        Assert.Null(Circle(editor).ShapePoints);
    }

    [Fact]
    public async Task ADragThatEndsAfterASave_IsKept()
    {
        await using var editor = await HistoryEditor.PanelAsync();
        await editor.Copy.PressAsync("Edit hold shape");
        await editor.Copy.TapAsync(EditorWall.Circle);
        await editor.InvokeAsync("SetHoldName", editor.Editor.Holds.Single(h => h.Id == EditorWall.Outline), "Renamed");

        await editor.InvokeAsync("SaveChanges");      // while the pointer is still down
        await editor.ShapeAsync(EditorWall.Circle, "drag", EditorWall.Octagon(0.05));

        Assert.Equal(EditorWall.Octagon(0.05)[1].Dx, Circle(editor).ShapePoints?[1].Dx);
    }

    [Fact]
    public async Task AnOutlineStoredLater_IsNotTakenForTheOfferedOne()
    {
        using var harness = new WallTestHarness();
        var shown = (await harness.SeedWallAsync(1))[0].Clone();
        var editor = StaleEditor.Open(harness.WallService, [shown]);
        StaleEditor.Call(editor, "BeginShapeEdit", shown);
        StaleEditor.Call(editor, "set_ShapeEditHoldId", (Guid?)null);
        var readAgain = shown.Clone();
        readAgain.ShapePoints = ShapePoint.DefaultOctagon(readAgain.Radius);
        editor.Holds[0] = readAgain;
        StaleEditor.Call(editor, "OnParametersSet");

        StaleEditor.Call(editor, "SetHoldName", readAgain, "Renamed");
        await StaleEditor.Save(editor);

        Assert.NotNull(Assert.Single(editor.Holds).ShapePoints);
    }

    [Theory]
    [InlineData("AddShapePoint", 9)]
    [InlineData("RemoveShapePoint", 7)]
    public async Task PlusAndMinus_GiveARoundHoldItsOutline(string button, int points)
    {
        await using var editor = await PickedAsync();

        await editor.InvokeAsync(button);

        Assert.Equal(points, Circle(editor).ShapePoints?.Count);
        Assert.True(await editor.UndoAsync());
        Assert.Null(Circle(editor).ShapePoints);
    }

    [Fact]
    public async Task SmoothOutline_GivesARoundHoldACurve()
    {
        await using var editor = await PickedAsync();

        await editor.InvokeAsync("ToggleSmoothOutline", Circle(editor));

        Assert.NotNull(Circle(editor).ShapeControlPoints);
        Assert.True(await editor.UndoAsync());
        Assert.Null(Circle(editor).ShapePoints);
    }

    private static async Task<HistoryEditor> PickedAsync()
    {
        var editor = await HistoryEditor.PanelAsync();
        await editor.Copy.PressAsync("Edit hold shape");
        await editor.Copy.TapAsync(EditorWall.Circle);
        return editor;
    }

    private static Hold Circle(HistoryEditor editor) => editor.Editor.Holds.Single(h => h.Id == EditorWall.Circle);
}
