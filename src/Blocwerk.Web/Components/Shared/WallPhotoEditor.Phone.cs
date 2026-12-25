// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Web.Components.Shared.Toolbar;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;

namespace Blocwerk.Web.Components.Shared;

/// <summary>
/// The new face fills the window, and whatever opens lies on the photo, so that never moves. The markup is the same at every
/// width: wall-editor-phone.css puts a row above and two below the photo, wall-editor-wide.css the tools in a rail at the left.
/// "Phone" in the names here is what only the narrow one has.
/// </summary>
public partial class WallPhotoEditor
{
    /// <summary>What the page offers in the editor's own rows. Null, the default, where the editor is only a part of a page.</summary>
    [Parameter]
    public WallEditorPage? Page { get; set; }

    private string? phoneMenu;
    private bool filledScreen;
    private bool isOpen;

    /// <summary>Counts the openings: the bar forgets with each what was used last.</summary>
    private int visit;

    private bool HasPhoneFace => HasNewFace && Page is not null;

    private string ShellClass =>
        HasPhoneFace ? IsForOneTask ? "wall-phone is-one-task" : "wall-phone" : placement == ToolbarPlacement.Sidebar ? "with-sidebar" : string.Empty;

    /// <summary>
    /// After the photo has its size: on a phone it fills the height. Each visit begins with Select and the first tool of each
    /// group. The tool the member's settings remember is for today's toolbar and stays as it is. When editing ends the whole
    /// photo is shown again, because the same element shows the wall then.
    /// </summary>
    private async Task FillScreenAsync()
    {
        if (HasPhoneFace)
        {
            var (opened, held) = (!isOpen, _mode);
            filledScreen = await JS.InvokeAsync<bool>("bwWallPhone.open", _viewportRef, WallFraming.TryComputeFrame(BorderPoints, Holds));
            isOpen = true;      // not before: a call that fails is made again, and is the opening then

            // Whatever was touched while the browser answered stays: a menu that was opened, a tool that was picked.
            var toSelect = !IsForOneTask && ((opened && _mode == held) || (filledScreen && _mode == HoldTouchupTool.None));
            if (toSelect)
            {
                tools.SetTool(HoldTouchupTool.Move);
                ClearToolState(HoldTouchupTool.Move);
            }

            // Drawn once, with the tool set: the bar would else remember the one of the visit before.
            if (toSelect || opened)
            {
                visit += opened ? 1 : 0;
                StateHasChanged();
            }
        }
        else if (isOpen || filledScreen || (!CanEdit && (phoneMenu is not null || layersOpen)))
        {
            var zoomed = isOpen || filledScreen;
            (isOpen, filledScreen, phoneMenu, layersOpen) = (false, false, null, false);        // nothing stays open for the next visit
            if (!zoomed)
            {
                return;
            }

            await JS.InvokeVoidAsync("bwViewport.zoomTo", _viewportRef, 1.0);
        }
    }

    /// <summary>Closes the menu that is open, for a host that has Escape itself.</summary>
    /// <returns>Whether one was open.</returns>
    public bool CloseMenu()
    {
        var wasOpen = phoneMenu is not null;
        phoneMenu = null;
        return wasOpen;
    }

    private void PickOnPhone(HoldTouchupTool tool)
    {
        phoneMenu = null;
        SetMode(tool);
    }

    /// <summary>
    /// A second press on a tool of the bar or the rail that has no relatives. On a wide screen it is put away: without a tool a
    /// drag moves only the photo, never a hold.
    /// </summary>
    private void PutToolAway()
    {
        if (!filledScreen && !IsForOneTask)
        {
            PickOnPhone(HoldTouchupTool.None);
        }
    }

    /// <summary>
    /// On a wide screen a press on the photo closes the menu, and does nothing else: meant for the menu, it must not delete a hold.
    /// On a phone the menu covers what one would press.
    /// </summary>
    private bool CloseMenuFromPhoto()
    {
        if (filledScreen || phoneMenu is null)
        {
            return false;
        }

        phoneMenu = null;
        return true;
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
}
