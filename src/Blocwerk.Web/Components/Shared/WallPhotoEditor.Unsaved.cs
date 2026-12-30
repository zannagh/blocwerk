// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Shared;

/// <summary>Tells the page when there is something to lose, so that it can ask before the editor is left.</summary>
public partial class WallPhotoEditor
{
    private bool toldUnsaved;

    /// <summary>Unsaved changes are there (true), or saved or discarded (false). Null where the page does not ask.</summary>
    [Parameter]
    public Func<bool, Task>? OnUnsavedChanged { get; set; }

    /// <summary>Whether this hold was changed here and is not saved yet.</summary>
    /// <param name="holdId">The hold.</param>
    /// <returns>Whether it was.</returns>
    public bool HasUnsavedEditOf(Guid holdId) => _updatedHoldIds.Contains(holdId);

    private Task TellUnsavedAsync()
    {
        if (OnUnsavedChanged is null || toldUnsaved == HasUnsavedChanges)
        {
            return Task.CompletedTask;
        }

        toldUnsaved = HasUnsavedChanges;
        return OnUnsavedChanged(toldUnsaved);
    }
}
