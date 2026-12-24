// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Web.Components.Shared.Toolbar;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Blocwerk.Web.Components.Shared;

/// <summary>
/// The new face on a phone: the editor fills the screen, with a row above and two below the photo, and whatever opens lies
/// on the photo, so that never moves. The markup is the same at every width; wall-editor-phone.css shows it up to 720 px.
/// </summary>
public partial class WallPhotoEditor
{
    /// <summary>What the page offers in the editor's own rows. Null, the default, where the editor is only a part of a page.</summary>
    [Parameter]
    public WallEditorPage? Page { get; set; }

    private string? phoneMenu;
    private bool leaveAsked;
    private bool filledScreen;

    private bool HasPhoneFace => HasNewFace && Page is not null;

    private string ShellClass =>
        (placement == ToolbarPlacement.Sidebar ? "with-sidebar" : string.Empty) + (HasPhoneFace ? " wall-phone" : string.Empty);

    /// <summary>
    /// After the photo has its size: on a phone it fills the height, and there is always a tool. When editing ends the
    /// whole photo is shown again, because the same element shows the wall then.
    /// </summary>
    private async Task FillScreenAsync()
    {
        if (HasPhoneFace)
        {
            filledScreen = await JS.InvokeAsync<bool>("bwWallPhone.open", _viewportRef);
            if (filledScreen && _mode == HoldTouchupTool.None && !_showUsage)
            {
                tools.SetTool(HoldTouchupTool.Move);
                StateHasChanged();
            }
        }
        else if (filledScreen)
        {
            filledScreen = false;
            await JS.InvokeVoidAsync("bwViewport.zoomTo", _viewportRef, 1.0);
        }
    }

    private void PickOnPhone(HoldTouchupTool tool)
    {
        phoneMenu = null;
        SetMode(tool);
    }

    private void ToggleMenu(string menu)
    {
        layersOpen = false;
        phoneMenu = phoneMenu == menu ? null : menu;
    }

    private void ToggleLayers()
    {
        phoneMenu = null;
        layersOpen = !layersOpen;
    }

    private Task UsageFromLayers()
    {
        layersOpen = false;
        return ToggleUsageMode();
    }

    private Task LeaveAsync()
    {
        if (HasUnsavedChanges)
        {
            leaveAsked = true;
            return Task.CompletedTask;
        }

        return Page!.Close.InvokeAsync();
    }

    private async Task LeaveAnywayAsync()
    {
        leaveAsked = false;
        await Page!.Close.InvokeAsync();
    }
}
