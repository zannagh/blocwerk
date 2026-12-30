// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Reflection;
using Blocwerk.Core.Entities;
using Blocwerk.Web.Components.Shared;

namespace Blocwerk.Core.Tests.EditorCopies;

/// <summary>
/// The page renders again while something is being dragged, and hands the editor the same holds. What is dragged must
/// still be saved, and Discard must still bring back what was there before.
/// </summary>
public class StaleEditorDragTests
{
    [Theory]
    [InlineData("move", "X")]
    [InlineData("outline", "ShapePoints")]
    [InlineData("pull", "PullDy")]
    [InlineData("squeeze", "SqueezeDx")]
    [InlineData("tilt", "ShapePoints")]
    public async Task ARenderDuringADrag_LosesNothing(string drag, string field)
    {
        var page = await DraggingEditor.OpenAsync();
        await using var copy = page.Copy;
        var id = await page.DragAsync(drag);

        await copy.PressAsync("Save");

        var sent = Assert.IsType<WallPhotoEditor.BatchChanges>(page.Sent);
        var hold = Assert.Single(sent.Updated, h => h.Id == id);
        Assert.Contains(field, HoldFields.Differences(sent.Before[id], hold));
    }

    [Theory]
    [InlineData("move")]
    [InlineData("outline")]
    [InlineData("pull")]
    [InlineData("squeeze")]
    [InlineData("tilt")]
    public async Task DiscardAfterSuchADrag_BringsBackTheHoldAsItWas(string drag)
    {
        var page = await DraggingEditor.OpenAsync();
        await using var copy = page.Copy;
        var before = EditorWall.Holds();
        var id = await page.DragAsync(drag);

        await copy.CallAsync<WallPhotoEditor>("discard", e =>
        {
            typeof(WallPhotoEditor).GetMethod("DiscardChanges", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(e, []);
            return Task.FromResult(string.Empty);
        });

        var now = ((WallPhotoEditor)copy.Component).Holds.Single(h => h.Id == id);
        Assert.Empty(HoldFields.Differences(before.Single(h => h.Id == id), now));
    }

    [Fact]
    public async Task AChoiceThatWasUndone_IsNoLongerSentAsChosen()
    {
        var page = await DraggingEditor.OpenAsync();
        await using var copy = page.Copy;
        var editor = (WallPhotoEditor)copy.Component;
        await copy.PressAsync("Select / Move");
        await copy.TapAsync(EditorWall.Circle);
        await copy.SetAsync("tick", "change", e => e["type"] == "checkbox", true);
        await copy.SetAsync("untick", "change", e => e["type"] == "checkbox", false);
        await copy.CallAsync<WallPhotoEditor>("undo both", e => Task.FromResult($"{e.UndoEdit() is not null} {e.UndoEdit() is not null}"));
        await copy.PressAsync("Name hold");
        await copy.TapAsync(EditorWall.Circle);
        await copy.SetAsync("type a name", "input", e => e["placeholder"] == "Hold name...", "Renamed");
        await copy.PressAsync("OK");
        Assert.False(editor.Holds.Single(h => h.Id == EditorWall.Circle).IsOnKickboard);

        await copy.PressAsync("Save");

        Assert.Equal([nameof(Hold.Name)], page.Sent!.Chosen[EditorWall.Circle]);
    }
}
