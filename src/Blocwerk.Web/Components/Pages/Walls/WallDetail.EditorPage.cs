// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Web.Components.Shared;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Pages.Walls;

/// <summary>What the wall page hands to its editor for the editor's own rows.</summary>
public partial class WallDetail
{
    private WallEditorPage PanelEditorPage => new(
        _livePanels.FindIndex(p => p.Id == _editingPanel?.Id) + 1,
        _livePanels.Count,
        _livePanels.Count > 1 && !_confirmingPanelStep,
        EventCallback.Factory.Create(this, ToggleEditing),
        EventCallback.Factory.Create<int>(this, StepEditingPanel),
        CanCropPanel ? EventCallback.Factory.Create(this, OpenCropTool) : default,
        _wall?.Name);

    private WallEditorPage SinglePhotoEditorPage => new(1, 1, false, EventCallback.Factory.Create(this, ToggleEditing), default, default, _wall?.Name);
}
