// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Configuration;
using Microsoft.AspNetCore.Components;

namespace Blocwerk.Web.Components.Shared;

/// <summary>
/// The editor's new face, behind <see cref="NewWallEditorWalls"/>. The same component shows a wall to members and guests,
/// so the switch alone is not enough: only somebody who edits gets it.
/// </summary>
public partial class WallPhotoEditor
{
    [Inject]
    private BlocwerkSettings InstallationSettings { get; set; } = default!;

    private bool HasNewFace => CanEdit && InstallationSettings.NewEditorWalls.Has(WallId);

    /// <summary>A stroke width that keeps its size on screen: sized here today, by the browser in the new face.</summary>
    private string HandleStroke(double units) => HasNewFace ? BrowserSize.Length(units) : F(units * HandleScale);

    /// <summary>The same for a handle's radius, as an addition to its style; nothing today, where the attribute has it.</summary>
    private string? HandleRadius(double units) => HasNewFace ? $"; r: {BrowserSize.Length(units)}" : null;
}
