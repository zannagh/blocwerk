// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Web.Components.Shared;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Core.Tests.EditorCopies;

/// <summary>What ends the editor's history: after a save, a Discard, another panel or a tool that writes at once.</summary>
public sealed class EditorHistoryEndTests : EditorCopyTests
{
    public static TheoryData<string> WritingAtOnce() => new()
    {
        "mark changed", "mark unchanged", "make actual", "merge virtual", "join virtual",
        "mark in the options", "restructured", "other holds", "other panel",
    };

    [Theory]
    [MemberData(nameof(WritingAtOnce))]
    public async Task WhatIsWrittenAtOnceOrHandedInAnewEndsIt(string what)
    {
        await using var editor = await HistoryEditor.PanelAsync();
        await EditAsync(editor);
        Assert.True(await editor.UndoAsync());

        await EndAsync(editor, what);

        Assert.False(await editor.CanUndoAsync());
        Assert.False(await editor.CanRedoAsync());
    }

    [Theory]
    [InlineData("Save Changes")]
    [InlineData("Discard")]
    public async Task SaveAndDiscardEndIt_AndTheNextStepStartsFromThere(string button)
    {
        await using var editor = await HistoryEditor.PanelAsync();
        await EditAsync(editor);
        await editor.Copy.PressAsync(button);
        Assert.False(await editor.CanUndoAsync());

        var there = editor.State();
        await editor.MoveAsync(EditorWall.Foot, 0.02, 0.02);      // the Move tool is still picked
        Assert.True(await editor.UndoAsync());

        Assert.Null(there.Differences(editor.State()));
    }

    [Fact]
    public async Task ADeploySaveEndsIt()
    {
        await using var editor = await HistoryEditor.PanelAsync();
        await EditAsync(editor);

        await editor.Copy.CallAsync<WallPhotoEditor>("save before a deploy", async e => $"{(await e.FlushForDeployAsync()).Outcome}");

        Assert.False(await editor.CanUndoAsync());
    }

    [Fact]
    public async Task APartialSaveEndsIt_AndWhatStayedIsStillThereAfterAnUndo()
    {
        await using var copy = await PageCopy.OpenAsync<WallPhotoEditor>(c =>
        {
            var parameters = EditorPlaces.Panel(c, EditorWall.Panel, EditorWall.Holds());
            parameters[nameof(WallPhotoEditor.OnBatchSave)] = EventCallback.Factory.Create<WallPhotoEditor.BatchChanges>(c, batch =>
            {
                batch.Outcome = new HoldBatchOutcome();
                batch.Outcome.NotUpdated.Add(EditorWall.Foot);
            });
            return parameters;
        }, HistoryEditor.WithNewFace);
        await copy.PressAsync("Select / Move");
        await copy.CallAsync<WallPhotoEditor>("drag two", e => Task.FromResult(
            $"{e.CommitHoldMove(EditorWall.Foot.ToString(), 0.02, 0)} {e.CommitHoldMove(EditorWall.Circle.ToString(), 0.02, 0)}"));
        await copy.PressAsync("Save Changes");

        var editor = (WallPhotoEditor)copy.Component;
        var kept = editor.Holds.First(h => h.Id == EditorWall.Foot).X;
        await copy.CallAsync<WallPhotoEditor>("edit again and undo", e =>
        {
            var before = e.CanUndo;
            e.CommitHoldMove(EditorWall.Foot.ToString(), 0.02, 0);
            e.UndoEdit();
            return Task.FromResult($"{before}");
        });

        Assert.Equal(kept, editor.Holds.First(h => h.Id == EditorWall.Foot).X);
        Assert.Equal([EditorWall.Foot], editor.EditLists.Updated);
        Assert.False(editor.CanUndo);
    }

    [Fact]
    public async Task DecisionsThePageKeptAreWhereItStarts()
    {
        await using var editor = await HistoryEditor.PanelAsync();

        await editor.Copy.CallAsync<WallPhotoEditor>("put back what was kept", e =>
        {
            e.RedraftKeptDecisions([EditorWall.Foot], [EditorWall.Circle]);
            return Task.FromResult(string.Empty);
        });

        Assert.True(editor.Editor.HasUnsavedChanges);
        Assert.False(await editor.CanUndoAsync());
    }

    [Fact]
    public async Task NothingIsTakenBackWhileASaveIsUnderWay()
    {
        WallPhotoEditor? saving = null;
        bool? could = null;
        await using var copy = await PageCopy.OpenAsync<WallPhotoEditor>(c =>
        {
            var parameters = EditorPlaces.Panel(c, EditorWall.Panel, EditorWall.Holds());
            parameters[nameof(WallPhotoEditor.OnBatchSave)] = EventCallback.Factory.Create<WallPhotoEditor.BatchChanges>(c, batch =>
            {
                could = saving!.CanUndo;
                batch.Rejected = true;
            });
            return parameters;
        }, HistoryEditor.WithNewFace);
        saving = (WallPhotoEditor)copy.Component;
        await copy.PressAsync("Select / Move");
        await copy.CallAsync<WallPhotoEditor>("drag", e => Task.FromResult($"{e.CommitHoldMove(EditorWall.Foot.ToString(), 0.02, 0)}"));
        await copy.PressAsync("Save Changes");

        Assert.False(could);
        Assert.True(saving.CanUndo);      // the save was rejected: everything is still pending, and so are its steps
    }

    [Fact]
    public async Task DiscardingAMarkKeepsTheHoldsHandedInSince()
    {
        await using var editor = await HistoryEditor.PanelAsync();
        await editor.InvokeAsync("ToggleMarkChangedAsync", EditorWall.Circle);
        var holds = EditorWall.Holds();
        var first = holds[0];
        await editor.Copy.GiveAsync("new holds", EditorPlaces.Panel(editor.Copy, EditorWall.Panel, holds));

        await editor.InvokeAsync("DiscardChanges");

        Assert.Same(first, editor.Editor.Holds[0]);
        Assert.False(editor.Editor.HasUnsavedChanges);
    }

    private static async Task EditAsync(HistoryEditor editor)
    {
        await editor.Copy.PressAsync("Select / Move");
        await editor.MoveAsync(EditorWall.Foot, 0.02, 0.02);
    }

    private static Task EndAsync(HistoryEditor editor, string what) => what switch
    {
        "mark changed" => editor.InvokeAsync("ConfirmMarkChanged", EditorWall.Circle),
        "mark unchanged" => editor.InvokeAsync("RestoreUnchangedBoulders", EditorWall.Changed),
        "mark in the options" => editor.InvokeAsync("MarkSelectedModified", EditorWall.Circle),
        "make actual" => ToolAsync(editor, "Make a virtual hold actual", "Make actual as-is", EditorWall.Virtual),
        "merge virtual" => ToolAsync(editor, "Make a virtual hold actual", "Confirm merge", EditorWall.Virtual, EditorWall.New),
        "join virtual" => ToolAsync(editor, "Join duplicate virtual holds", "Confirm join", EditorWall.Virtual, EditorWall.SecondVirtual),
        "restructured" => editor.InvokeAsync("TellRestructuredAsync"),
        "other holds" => GiveAsync(editor, EditorWall.Panel),
        _ => GiveAsync(editor, EditorWall.NextPanel),
    };

    private static async Task ToolAsync(HistoryEditor editor, string tool, string confirm, params Guid[] taps)
    {
        await editor.Copy.PressAsync(tool);
        foreach (var hold in taps)
        {
            await editor.Copy.TapAsync(hold);
        }

        await editor.Copy.PressAsync(confirm);
    }

    private static Task GiveAsync(HistoryEditor editor, Guid panel) =>
        editor.Copy.GiveAsync("new holds", EditorPlaces.Panel(editor.Copy, panel, EditorWall.Holds()));
}
