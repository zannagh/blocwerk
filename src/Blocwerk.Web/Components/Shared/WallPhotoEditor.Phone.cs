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
    private bool filledScreen;

    /// <summary>Counts the openings on a phone: the bar forgets with each what was used last.</summary>
    private int visit;

    private bool HasPhoneFace => HasNewFace && Page is not null;

    private string ShellClass =>
        (placement == ToolbarPlacement.Sidebar ? "with-sidebar" : string.Empty) + (HasPhoneFace ? " wall-phone" : string.Empty);

    /// <summary>
    /// After the photo has its size: on a phone it fills the height, and each visit begins with Select and the first tool of
    /// each group. The tool the member's settings remember is for the wide toolbar and stays as it is. When editing ends
    /// the whole photo is shown again, because the same element shows the wall then.
    /// </summary>
    private async Task FillScreenAsync()
    {
        if (HasPhoneFace)
        {
            var (opened, held) = (!filledScreen, _mode);
            filledScreen = await JS.InvokeAsync<bool>("bwWallPhone.open", _viewportRef);

            // Whatever was touched while the browser answered stays: a menu that was opened, a tool that was picked.
            var toSelect = filledScreen && ((opened && _mode == held) || _mode == HoldTouchupTool.None) && !_showUsage;
            if (toSelect)
            {
                tools.SetTool(HoldTouchupTool.Move);
                ClearToolState(HoldTouchupTool.Move);
            }

            // Drawn once, with the tool set: a new bar would remember the one of the visit before.
            if (toSelect || (filledScreen && opened))
            {
                visit += opened ? 1 : 0;
                StateHasChanged();
            }
        }
        else if (filledScreen)
        {
            (filledScreen, phoneMenu, layersOpen) = (false, null, false);        // nothing stays open for the next visit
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
}
