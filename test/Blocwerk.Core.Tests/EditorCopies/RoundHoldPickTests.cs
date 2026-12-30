// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Tests.EditorCopies;

/// <summary>Picking a round hold with the Shape tool is not an edit: only dragging its outline is.</summary>
public class RoundHoldPickTests
{
    [Fact]
    public async Task PickingARoundHold_IsNoChange()
    {
        await using var editor = await PickedAsync();

        Assert.False(editor.Editor.HasUnsavedChanges);
        Assert.Null(Circle(editor).ShapePoints);
        Assert.Equal(8, HandlesOffered(editor));      // there is something to drag
        Assert.False(await editor.CanUndoAsync());
    }

    [Theory]
    [InlineData("another hold")]
    [InlineData("another tool")]
    public async Task LetGoUnedited_ItIsRoundAgain(string how)
    {
        await using var editor = await PickedAsync();

        if (how == "another hold")
        {
            await editor.Copy.TapAsync(EditorWall.Outline);
        }
        else
        {
            await editor.Copy.PressAsync("Select / Move");
        }

        Assert.Null(Circle(editor).ShapePoints);
        Assert.False(editor.Editor.HasUnsavedChanges);
    }

    [Fact]
    public async Task ADraggedOutline_IsKept()
    {
        await using var editor = await PickedAsync();
        await editor.ShapeAsync(EditorWall.Circle, "drag", EditorWall.Octagon(0.05));

        await editor.Copy.PressAsync("Select / Move");

        Assert.Equal(EditorWall.Octagon(0.05)[1].Dx, Circle(editor).ShapePoints![1].Dx);
        Assert.True(editor.Editor.HasUnsavedChanges);
    }

    [Fact]
    public async Task DiscardAfterADrag_BringsBackTheCircle()
    {
        await using var editor = await PickedAsync();
        await editor.ShapeAsync(EditorWall.Circle, "drag", EditorWall.Octagon(0.05));

        await editor.InvokeAsync("DiscardChanges");

        Assert.Null(Circle(editor).ShapePoints);
    }

    [Fact]
    public async Task ASaveWhileItIsPicked_DoesNotGiveItAnOutline()
    {
        await using var editor = await PickedAsync();
        await editor.InvokeAsync("SetHoldName", Circle(editor), "Renamed");

        await editor.InvokeAsync("SaveChanges");

        Assert.Null(Circle(editor).ShapePoints);
    }

    [Fact]
    public async Task UndoingADragAfterLettingGo_LeavesItRound()
    {
        await using var editor = await PickedAsync();
        editor.Wait();
        await editor.ShapeAsync(EditorWall.Circle, "drag", EditorWall.Octagon(0.05));
        await editor.Copy.PressAsync("Select / Move");

        Assert.True(await editor.UndoAsync());

        Assert.Null(Circle(editor).ShapePoints);
        Assert.True(await editor.RedoAsync());
        Assert.Equal(EditorWall.Octagon(0.05)[1].Dx, Circle(editor).ShapePoints![1].Dx);
    }

    private static async Task<HistoryEditor> PickedAsync()
    {
        var editor = await HistoryEditor.PanelAsync();
        await editor.Copy.PressAsync("Edit hold shape");
        await editor.Copy.TapAsync(EditorWall.Circle);
        return editor;
    }

    private static int HandlesOffered(HistoryEditor editor) =>
        ((List<ShapePoint>)typeof(Web.Components.Shared.WallPhotoEditor)
            .GetMethod("ShapeEditPoints", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(editor.Editor, [Circle(editor)])!).Count;

    private static Hold Circle(HistoryEditor editor) => editor.Editor.Holds.Single(h => h.Id == EditorWall.Circle);
}
