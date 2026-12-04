// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.WallUndo;

/// <summary>What an undo does with the wall's 3D model.</summary>
public enum WallUndoModelKind
{
    /// <summary>There is none, or it shows the wall that comes back.</summary>
    Unchanged = 0,

    /// <summary>The earlier model is shown again.</summary>
    Earlier = 1,

    /// <summary>The model shows the undone wall and no earlier one is stored: no model is shown.</summary>
    Hidden = 2,
}
