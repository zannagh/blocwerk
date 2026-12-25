// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Web.Components.Shared.HoldHistory;
using Blocwerk.Web.Components.Shared.Toolbar;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Blocwerk.Web.Components.Shared;

/// <summary>Undo and redo as the new face offers them: buttons, keys, a line that says what it was, and the photo goes there.</summary>
public partial class WallPhotoEditor
{
    private string? undoSaid;

    /// <summary>Counts what was said, so that the same line twice is shown and read out twice.</summary>
    private int undoSaidCount;

    private bool UndoOffered => HasNewFace && HoldToolsAvailable;

    private ToolbarItem UndoItem => new()
    {
        Id = "undo", Kind = ToolbarItemKind.Command, Label = "Undo", ShortcutKey = "Ctrl+Z", Icon = WallUndoIcons.Undo,
        Visible = () => UndoOffered, Enabled = () => CanUndo,
        OnInvoke = EventCallback.Factory.Create(this, UndoAsync),
    };

    private ToolbarItem RedoItem => new()
    {
        Id = "redo", Kind = ToolbarItemKind.Command, Label = "Redo", ShortcutKey = "Ctrl+Shift+Z", Icon = WallUndoIcons.Redo,
        Visible = () => UndoOffered, Enabled = () => CanRedo,
        OnInvoke = EventCallback.Factory.Create(this, RedoAsync),
    };

    private Task UndoAsync() => SayAndShowAsync("Undone", UndoEdit(), undone: true);

    private Task RedoAsync() => SayAndShowAsync("Redone", RedoEdit(), undone: false);

    private async Task SayAndShowAsync(string done, WallEditStep? step, bool undone)
    {
        if (step is null)
        {
            return;
        }

        undoSaid = $"{done}: {WallEditWords.Of(step)}";
        undoSaidCount++;
        StateHasChanged();
        if (PlaceOf(step, undone) is not { } hold)
        {
            return;
        }

        try
        {
            await JS.InvokeVoidAsync("wallEditor.showPlace", _viewportRef, hold.X, hold.Y);
        }
        catch (Exception ex) when (ex is JSException or JSDisconnectedException)
        {
            // The step is done; only the photo stays where it was.
        }
    }

    // Where the hold is now, or was when it is gone; a mark changes no hold, only the list.
    private Hold? PlaceOf(WallEditStep step, bool undone) => step.Changes is [var change, ..]
        ? (undone ? change.Before ?? change.After : change.After ?? change.Before)
        : HoldById(step.Before.Marked.Except(step.After.Marked).Concat(step.After.Marked.Except(step.Before.Marked))
            .Select(id => (Guid?)id).FirstOrDefault());
}
