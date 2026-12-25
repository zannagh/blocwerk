// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Web.Components.Shared;

namespace Blocwerk.Core.Tests.EditorCopies;

/// <summary>
/// Every edit the wall editor offers, each one made, taken back and done again. An edit that does not tell the history
/// that it changes something fails here: add it, also when it is new.
/// </summary>
public sealed class EditorHistoryWalkTests : EditorCopyTests
{
    [Fact]
    public async Task EveryEditCanBeTakenBackAndDoneAgain_AndAllOfThemLeaveNothingUnsaved()
    {
        await using var editor = await HistoryEditor.SinglePhotoAsync();
        var start = editor.State();

        await AddAndMoveAsync(editor);
        await ChangeOneHoldAsync(editor);
        await NameAndPaintAsync(editor);
        await ShapeAsync(editor);
        await TiltAsync(editor);
        await PullAsync(editor);
        await StackMarkAndDeleteAsync(editor);

        while (await editor.UndoAsync())
        {
        }

        Assert.Null(start.Differences(editor.State()));
        Assert.False(editor.Editor.HasUnsavedChanges);
    }

    private static async Task AddAndMoveAsync(HistoryEditor editor)
    {
        await editor.Copy.PressAsync("Add hold");
        await editor.StepAsync("add", () => editor.TapPhotoAsync(250, 400));
        await editor.Copy.PressAsync("Select / Move");
        await editor.StepAsync("move with what sits on it", () => editor.MoveAsync(EditorWall.Pocket, 0.05, -0.02));
    }

    private static async Task ChangeOneHoldAsync(HistoryEditor editor)
    {
        var copy = editor.Copy;
        await copy.TapAsync(EditorWall.Circle);
        await editor.StepAsync("resize", () => editor.ResizeAsync(30));
        await editor.StepAsync("category", () => copy.PressAsync("Foot"));
        await editor.StepAsync("category back", () => copy.PressAsync("Hand"));
        await editor.StepAsync("kickboard", editor.CheckAsync);
        await editor.StepAsync("grip type", () => editor.SelectAsync("\"Jug\"", "Crimp"));
        await editor.StepAsync("colour", () => editor.SelectAsync("No colour", "blue"));
        await editor.StepAsync("material", () => editor.SelectAsync("\"DualTex\"", "Wood"));
        await editor.StepAsync("product", () => editor.InvokeAsync("SetSelectedProduct", editor.Editor.Holds.First(h => h.Id == EditorWall.Circle), EditorWall.Id(0xF1)));
        await copy.TapAsync(EditorWall.Outline);
        await editor.StepAsync("keep the suggested colour", () => copy.PressAsync("Keep the suggested colour"));
    }

    private static async Task NameAndPaintAsync(HistoryEditor editor)
    {
        var copy = editor.Copy;
        await copy.PressAsync("Name hold");
        await copy.TapAsync(EditorWall.Foot);
        await copy.SetAsync("type a name", "input", e => e["placeholder"] == "Hold name...", "Big blue");
        await editor.StepAsync("name", () => copy.PressAsync("OK"));
        await copy.PressAsync("Paint colour");
        await copy.PressAsync("Red");
        await editor.StepAsync("paint", () => copy.TapAsync(EditorWall.Plain));
        await copy.PressAsync("Pipette");
        await copy.TapAsync(EditorWall.Circle);
        await editor.StepAsync("pipette", () => copy.TapAsync(EditorWall.New));
    }

    private static async Task ShapeAsync(HistoryEditor editor)
    {
        var copy = editor.Copy;
        await copy.PressAsync("Edit hold shape");
        await editor.StepAsync("open a hold without an outline", () => copy.TapAsync(EditorWall.Kept));
        await copy.TapAsync(EditorWall.Outline);
        await editor.StepAsync("add a point", () => copy.PressAsync("Add a point"));
        await editor.StepAsync("remove a point", () => copy.PressAsync("Remove a point"));
        await editor.StepAsync("drag a point", () => editor.ShapeAsync(EditorWall.Outline, "drag", EditorWall.Octagon(0.05)));
        await editor.StepAsync("eraser", () => editor.ShapeAsync(EditorWall.Outline, "erase", EditorWall.Octagon(0.04)));
        await editor.StepAsync("brush", () => editor.ShapeAsync(EditorWall.Outline, "brush", EditorWall.Octagon(0.06)));
        await editor.StepAsync("smooth outline", editor.CheckAsync);
        await copy.TapAsync(EditorWall.Pocket);
        await editor.StepAsync("reset to circle", () => copy.PressAsync("Replace this hold's outline"));
    }

    private static async Task TiltAsync(HistoryEditor editor)
    {
        var copy = editor.Copy;
        await copy.PressAsync("Tilt hold shape");
        await copy.TapAsync(EditorWall.Outline);
        await editor.StepAsync("tilt", () => editor.TiltAsync(40));
        editor.Wait();
        await editor.TiltAsync(-25);
        await editor.StepAsync("reset the tilt", () => copy.PressAsync("Reset shape"));
    }

    private static async Task PullAsync(HistoryEditor editor)
    {
        var copy = editor.Copy;
        await copy.PressAsync("Pull direction");
        await copy.TapAsync(EditorWall.Circle);
        await editor.StepAsync("pull, a straight direction", () => copy.PressAsync("Pulled down"));
        await editor.StepAsync("pull, aimed", () => copy.TapAsync(EditorWall.Foot));
        await editor.StepAsync("clear the pull", () => copy.PressAsync("Clear"));
        await editor.StepAsync("pull, dragged", () => copy.CallAsync<WallPhotoEditor>(
            "drag from a hold's dot", async e => $"{await e.CommitPullDrag(EditorWall.New.ToString(), 0.03, 0.04)}"));
        await copy.PressAsync("Squeeze");
        await editor.StepAsync("squeeze", () => editor.SqueezeAsync(EditorWall.Foot));
        await editor.StepAsync("clear the squeeze", () => copy.PressAsync("Clear"));
    }

    private static async Task StackMarkAndDeleteAsync(HistoryEditor editor)
    {
        var copy = editor.Copy;
        await copy.PressAsync("Select / Move");
        await copy.TapAsync(EditorWall.Changed);
        await copy.PressAsync("Say that this hold is mounted ON another hold");
        await editor.StepAsync("stack", () => copy.TapAsync(EditorWall.New));
        await copy.TapAsync(EditorWall.Stacked);
        await editor.StepAsync("take off", () => copy.PressAsync("This hold is on the wall itself"));
        await editor.StepAsync("mark as changed", () => copy.PressAsync("Say the PHYSICAL hold"));
        await editor.StepAsync("take the mark back", () => copy.PressAsync("This hold will be marked"));
        await editor.StepAsync("delete the selected hold", () => copy.FireAsync(
            "press Del", "click", p => p.Find("click", e => e.Tag == "button" && e.Text == "Del"), new()));
        await copy.PressAsync("Delete hold");
        await editor.StepAsync("delete", () => copy.TapAsync(EditorWall.Plain));
        await copy.TapAsync(EditorWall.Circle);
        await editor.StepAsync("delete a hold that boulders use", () => copy.PressAsync("Delete on save"));
    }
}
