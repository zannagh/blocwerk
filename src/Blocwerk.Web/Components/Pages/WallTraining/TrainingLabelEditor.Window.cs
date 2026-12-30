// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Configuration;
using Blocwerk.Core.WallTraining;
using Blocwerk.Web.Components.Shared;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.WallTraining;

/// <content>
/// In the wall editor's new face the page shows the photo, and a button opens it for editing in the whole window. The holds
/// not checked yet are a highlight there, because the page's own buttons for them are covered.
/// </content>
public partial class TrainingLabelEditor
{
    private bool inWindow;

    /// <summary>The last save did not happen: its reason lies over the editor.</summary>
    private bool refused;

    private UnsavedHoldsGuard? unsavedHolds;

    [Inject]
    private BlocwerkSettings InstallationSettings { get; set; } = default!;

    private bool OpensInWindow => draft?.Editable == true && !InstallationSettings.OldWallEditor;

    private WallEditorPage EditorPage => new(1, 1, false, EventCallback.Factory.Create(this, CloseWindowAsync), default, default, "Holds on this photo");

    private IReadOnlyList<WallHighlight> Highlights => inWindow ? [TrainingUncheckedHighlight.Of(draft?.Unchecked ?? [], draft?.Labels ?? TrainingLabels.Empty)] : [];

    private Task OnUnsavedHolds(bool unsaved) => unsavedHolds?.SetUnsavedAsync(unsaved) ?? Task.CompletedTask;

    private async Task CloseWindowAsync()
    {
        var unsaved = editor?.HasUnsavedChanges == true;
        if (unsavedHolds is not null && !await unsavedHolds.MayLeaveAsync())
        {
            return;
        }

        inWindow = false;
        if (unsaved)
        {
            await ReloadAsync();      // the changes were given up: the page shows the saved holds again
        }
    }
}
