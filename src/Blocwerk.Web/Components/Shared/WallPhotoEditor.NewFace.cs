// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Configuration;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Shared;

/// <summary>
/// The editor's new face, behind <see cref="NewWallEditorWalls"/>. The same component shows a wall to members and guests,
/// so the switch alone is not enough: only somebody who edits gets it. For the border alone that is once it was opened, with a page.
/// </summary>
public partial class WallPhotoEditor
{
    [Inject]
    private BlocwerkSettings InstallationSettings { get; set; } = default!;

    private bool HasNewFace => (CanEdit || (BorderToolAvailable && Page is not null)) && InstallationSettings.NewEditorWalls.Has(WallId);

    /// <summary>For one task only, one outline or the border: no highlights, no layers, and it opens with its own tool. The border has no bar of tools.</summary>
    private bool IsForOneTask => BorderOnly || Page?.Tools is not null;

    private bool HasHighlights => HasNewFace && !IsForOneTask;

    /// <summary>With one hold only, each of its tools has it at once: there is nothing to choose.</summary>
    private void HoldTheOnlyOne(HoldTouchupTool mode)
    {
        if (Page?.Tools is null || Holds.FirstOrDefault(h => h.Id == InitialShapeEditHoldId) is not { } hold)
        {
            return;
        }

        if (mode == HoldTouchupTool.Shape)
        {
            BeginShapeEdit(hold);
        }
        else if (mode == HoldTouchupTool.ShapeTilt)
        {
            BeginShapeTilt(hold);
        }
    }

    /// <summary>A stroke width that keeps its size on screen: sized here today, by the browser in the new face.</summary>
    private string HandleStroke(double units) => HasNewFace ? BrowserSize.Length(units) : F(units * HandleScale);

    /// <summary>A handle's radius, and that it is round, as an addition to its style; nothing today, where the attribute has it.</summary>
    private string? HandleRadius(double units) => HasNewFace ? $"; {BrowserSize.Round(units)}" : null;
}
