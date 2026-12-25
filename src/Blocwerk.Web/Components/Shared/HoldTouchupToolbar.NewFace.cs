// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Configuration;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Shared;

/// <content>
/// The bar's new face, behind <see cref="NewWallEditorWalls"/>: the four tools with their names, as in the wall editor's own
/// bar, and above them one row that says what a tap does and has the size. What a press does is the same code as today's.
/// </content>
public partial class HoldTouchupToolbar
{
    /// <summary>The wall whose holds are touched up: whether it has the new face hangs on it.</summary>
    [Parameter] public Guid WallId { get; set; }

    /// <summary>Whether the step around it picks the tools by keys too, so that the new face may name them.</summary>
    [Parameter] public bool HasKeys { get; set; } = true;

    [Inject]
    private BlocwerkSettings InstallationSettings { get; set; } = default!;

    private bool HasNewFace => InstallationSettings.NewEditorWalls.Has(WallId);

    private string NewSizeLabel => HasSelection ? "Size of this hold" : "Size of new holds";

    private string NewHint => Tool switch
    {
        HoldTouchupTool.Add => "Tap the photo where a hold is missing.",
        HoldTouchupTool.Delete => "Tap a hold to delete it.",
        HoldTouchupTool.Pipette => "Tap a hold: the ones you add next get its size.",
        HoldTouchupTool.Move => "Tap a hold to pick it, or drag it into place.",
        _ => "Tap a hold to pick it. Choose a tool to change something.",
    };

    private string NewTitle(string does, string key) => HasKeys ? $"{does} ({key})" : does;
}
