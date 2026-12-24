// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Web.Components.Shared;

namespace Blocwerk.Core.Tests.EditorCopies;

/// <summary>What is one step of the editor's history, and how many there are.</summary>
public sealed class EditorHistoryRulesTests : EditorCopyTests
{
    [Fact]
    public async Task ASliderOnItsWayIsOneStep_ASecondOneLaterIsAnother()
    {
        await using var editor = await SelectedAsync(EditorWall.Circle);
        var start = editor.State();
        foreach (var size in new[] { 24, 27, 30 })
        {
            editor.Blink();
            await editor.ResizeAsync(size);
        }

        var first = editor.State();
        editor.Wait();
        await editor.ResizeAsync(35);

        Assert.True(await editor.UndoAsync());
        Assert.Null(first.Differences(editor.State()));
        Assert.True(await editor.UndoAsync());
        Assert.Null(start.Differences(editor.State()));
        Assert.False(await editor.UndoAsync());
    }

    [Fact]
    public async Task ASliderOnAPocketIsOneStep_ThoughItsFirstMoveDropsTheHoles()
    {
        await using var editor = await SelectedAsync(EditorWall.Pocket);
        Assert.NotNull(editor.Editor.Holds.First(h => h.Id == EditorWall.Pocket).ShapeHoles);
        var start = editor.State();
        await editor.ResizeAsync(30);
        editor.Blink();
        await editor.ResizeAsync(33);

        Assert.True(await editor.UndoAsync());
        Assert.Null(start.Differences(editor.State()));
        Assert.False(await editor.CanUndoAsync());
    }

    [Fact]
    public async Task QuickEditsOfOtherHoldsOrOtherFieldsStaySeparate()
    {
        await using var editor = await SelectedAsync(EditorWall.Circle);
        await editor.ResizeAsync(30);
        await editor.CheckAsync();
        await editor.Copy.TapAsync(EditorWall.Foot);
        await editor.CheckAsync();

        Assert.True(await editor.UndoAsync());
        Assert.True(await editor.UndoAsync());
        Assert.True(await editor.UndoAsync());
        Assert.False(await editor.UndoAsync());
    }

    [Fact]
    public async Task TwoDragsOfOneHoldAreTwoSteps()
    {
        await using var editor = await SelectedAsync(EditorWall.Circle);
        await editor.MoveAsync(EditorWall.Circle, 0.02, 0.02);
        editor.Blink();
        await editor.MoveAsync(EditorWall.Circle, 0.02, 0.02);

        Assert.True(await editor.UndoAsync());
        Assert.True(await editor.UndoAsync());
        Assert.False(editor.Editor.HasUnsavedChanges);
    }

    [Fact]
    public async Task QuickStrokesAndPointsOnOneHoldAreEachAStep()
    {
        await using var editor = await HistoryEditor.PanelAsync();
        await editor.Copy.PressAsync("Edit hold shape");
        await editor.Copy.TapAsync(EditorWall.Outline);
        await editor.ShapeAsync(EditorWall.Outline, "brush", EditorWall.Octagon(0.05));
        editor.Blink();
        await editor.ShapeAsync(EditorWall.Outline, "brush", EditorWall.Octagon(0.06));
        editor.Blink();
        await editor.Copy.PressAsync("Add a point");
        editor.Blink();
        await editor.Copy.PressAsync("Add a point");

        for (var i = 0; i < 4; i++)
        {
            Assert.True(await editor.UndoAsync());
        }

        Assert.False(await editor.CanUndoAsync());
        Assert.False(editor.Editor.HasUnsavedChanges);
    }

    [Fact]
    public async Task TheSliderSoonAfterAnotherEditIsAStepOfItsOwn()
    {
        await using var editor = await SelectedAsync(EditorWall.Circle);
        await editor.MoveAsync(EditorWall.Circle, 0.02, 0.02);
        editor.Blink();
        await editor.ResizeAsync(30);

        Assert.True(await editor.UndoAsync());
        Assert.True(await editor.CanUndoAsync());
    }

    [Fact]
    public async Task UndoingTheMergeToolsSecondPick_LetsGoOfBoth()
    {
        await using var editor = await HistoryEditor.PanelAsync();
        var before = editor.Editor.Holds.Select(h => h.Id).ToHashSet();
        await editor.Copy.PressAsync("Add hold");
        await editor.TapPhotoAsync(250, 400);
        var added = editor.Editor.Holds.Single(h => !before.Contains(h.Id)).Id;
        await editor.Copy.PressAsync("Merge two holds");
        await editor.Copy.TapAsync(EditorWall.Circle);
        await editor.Copy.TapAsync(added);

        Assert.True(await editor.UndoAsync());

        Assert.DoesNotContain(editor.Copy.Page.Elements, e => e["stroke"] == "#ffd700");
    }

    [Fact]
    public async Task TheOldestOfMoreThanAHundredStepsIsDropped()
    {
        await using var editor = await SelectedAsync(EditorWall.Circle);
        for (var i = 0; i < 103; i++)
        {
            editor.Wait();
            await editor.CheckAsync();
        }

        var undone = 0;
        while (await editor.UndoAsync())
        {
            undone++;
        }

        Assert.Equal(100, undone);
        Assert.True(editor.Editor.Holds.First(h => h.Id == EditorWall.Circle).IsOnKickboard);
    }

    [Fact]
    public async Task ANewEditDropsWhatCouldBeDoneAgain()
    {
        await using var editor = await SelectedAsync(EditorWall.Circle);
        await editor.CheckAsync();
        await editor.UndoAsync();
        Assert.True(await editor.CanRedoAsync());

        await editor.ResizeAsync(30);

        Assert.False(await editor.CanRedoAsync());
        Assert.True(await editor.UndoAsync());
        Assert.False(await editor.UndoAsync());
    }

    [Fact]
    public async Task WhatChangesNothingIsNoStep()
    {
        await using var editor = await HistoryEditor.PanelAsync();
        await editor.Copy.PressAsync("Paint colour");
        await editor.Copy.PressAsync("Red");
        await editor.Copy.TapAsync(EditorWall.Plain);
        editor.Wait();
        await editor.Copy.TapAsync(EditorWall.Plain);

        Assert.True(await editor.UndoAsync());
        Assert.False(await editor.UndoAsync());
    }

    [Fact]
    public async Task TheOutlineAPageOpensIsWhereTheHistoryStarts()
    {
        await using var copy = await PageCopy.OpenAsync<WallPhotoEditor>(c =>
        {
            var parameters = EditorPlaces.Panel(c, EditorWall.Panel, EditorWall.Holds());
            parameters[nameof(WallPhotoEditor.InitialShapeEditHoldId)] = EditorWall.New;
            parameters.Remove(nameof(WallPhotoEditor.ResetToken));      // the page that opens an outline gives none
            return parameters;
        }, HistoryEditor.WithNewFace);

        var editor = (WallPhotoEditor)copy.Component;

        Assert.False(editor.CanUndo);
        Assert.True(editor.HasUnsavedChanges);
    }

    [Fact]
    public async Task TodaysEditorRecordsNothing()
    {
        await using var copy = await EditorPlaces.PanelAsync();
        await copy.PressAsync("Select / Move");
        await copy.CallAsync<WallPhotoEditor>("drag", e => Task.FromResult($"{e.CommitHoldMove(EditorWall.Foot.ToString(), 0.02, 0)}"));

        var editor = (WallPhotoEditor)copy.Component;

        Assert.True(editor.HasUnsavedChanges);
        Assert.False(editor.CanUndo);
    }

    private static async Task<HistoryEditor> SelectedAsync(Guid hold)
    {
        var editor = await HistoryEditor.PanelAsync();
        await editor.Copy.PressAsync("Select / Move");
        await editor.Copy.TapAsync(hold);
        return editor;
    }
}
