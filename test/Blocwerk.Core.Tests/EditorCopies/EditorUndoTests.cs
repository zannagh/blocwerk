// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Web.Components.Shared;

namespace Blocwerk.Core.Tests.EditorCopies;

/// <summary>Undo and redo as they are offered: when, by which keys, and what the line says.</summary>
public sealed class EditorUndoTests : EditorCopyTests
{
    [Fact]
    public async Task TheButtonsCanBePressedOnlyWhenThereIsAStep()
    {
        await using var editor = await SelectedAsync(EditorWall.Circle);
        Assert.Equal((false, false), Offered(editor));

        await editor.ResizeAsync(30);
        Assert.Equal((true, false), Offered(editor));
        await editor.Copy.PressAsync("Undo");
        Assert.Equal((false, true), Offered(editor));
        Assert.False(editor.Editor.HasUnsavedChanges);
        await editor.Copy.PressAsync("Redo");
        Assert.Equal((true, false), Offered(editor));

        await editor.Copy.PressAsync("Save Changes");
        Assert.Equal((false, false), Offered(editor));
    }

    [Fact]
    public async Task TheKeysDoTheSame_AndAreClaimedAlsoWithNothingToUndo()
    {
        await using var editor = await SelectedAsync(EditorWall.Circle);
        Assert.Contains("ctrl+z", editor.Copy.Keys);
        Assert.Contains("ctrl+shift+z", editor.Copy.Keys);

        await editor.CheckAsync();
        await editor.Copy.KeyAsync("ctrl+z");
        Assert.False(editor.Editor.HasUnsavedChanges);
        await editor.Copy.KeyAsync("ctrl+z");
        await editor.Copy.KeyAsync("ctrl+shift+z");
        Assert.True(editor.Editor.HasUnsavedChanges);
    }

    [Fact]
    public async Task TodaysEditorHasNeitherButtonsNorKeys()
    {
        await using var copy = await EditorPlaces.PanelAsync(OldFace.SwitchOn);

        Assert.Null(copy.Page.Button("Undo"));
        Assert.Null(copy.Page.Button("Redo"));
        Assert.DoesNotContain("ctrl+z", copy.Keys);
        Assert.DoesNotContain(copy.Page.Elements, e => e["class"] == "wall-said");
    }

    [Fact]
    public async Task TheLineSaysWhatItWas()
    {
        await using var editor = await SelectedAsync(EditorWall.Circle);
        await SaysAsync(editor, "changing the size", () => editor.ResizeAsync(30));
        await SaysAsync(editor, "changing the kickboard", editor.CheckAsync);
        await SaysAsync(editor, "changing the grip type", () => editor.SelectAsync("\"Jug\"", "Crimp"));
        await SaysAsync(editor, "changing the material and colour", () => editor.SelectAsync("\"DualTex\"", "Wood"));
        await SaysAsync(editor, "moving", () => editor.MoveAsync(EditorWall.Foot, 0.02, 0.02));
        await SaysAsync(editor, "moving 2 holds", () => editor.MoveAsync(EditorWall.Pocket, 0.02, 0.02));
        await SaysAsync(editor, "marking a hold as changed", () => editor.InvokeAsync("ToggleMarkChangedAsync", EditorWall.Circle));
        await editor.Copy.PressAsync("Edit hold shape");
        await editor.Copy.TapAsync(EditorWall.Outline);
        await SaysAsync(editor, "changing the outline", () => editor.ShapeAsync(EditorWall.Outline, "drag", EditorWall.Octagon(0.05)));
        await editor.Copy.PressAsync("Add hold");
        await SaysAsync(editor, "adding a hold", () => editor.TapPhotoAsync(250, 400));
        await editor.Copy.PressAsync("Delete hold");
        await SaysAsync(editor, "deleting", () => editor.Copy.TapAsync(EditorWall.Plain));
    }

    private static async Task SaysAsync(HistoryEditor editor, string what, Func<Task> edit)
    {
        editor.Wait();
        await edit();
        await editor.Copy.PressAsync("Undo");
        Assert.StartsWith("Undone: " + what, Line(editor), StringComparison.Ordinal);
        await editor.Copy.PressAsync("Redo");
        Assert.StartsWith("Redone: " + what, Line(editor), StringComparison.Ordinal);
        await editor.Copy.PressAsync("Undo");
    }

    private static string Line(HistoryEditor editor) =>
        Assert.Single(editor.Copy.Page.Elements, e => e["class"] == "wall-said").Text.Trim();

    private static (bool Undo, bool Redo) Offered(HistoryEditor editor) => (Can(editor, "Undo"), Can(editor, "Redo"));

    private static bool Can(HistoryEditor editor, string button) => !editor.Copy.Page.Button(button)!.Attributes.ContainsKey("disabled");

    private static async Task<HistoryEditor> SelectedAsync(Guid hold)
    {
        var editor = await HistoryEditor.PanelAsync();
        await editor.Copy.PressAsync("Select / Move");
        await editor.Copy.TapAsync(hold);
        return editor;
    }
}
