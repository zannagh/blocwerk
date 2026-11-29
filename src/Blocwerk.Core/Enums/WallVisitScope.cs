// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Enums;

/// <summary>What a one-time visit opens.</summary>
public enum WallVisitScope
{
    /// <summary>The whole wall, read-only: a visitor link a member shared.</summary>
    Wall = 0,

    /// <summary>
    /// Only the wall's 3D page, its geometry and imagery, read-only: the companion app's 3D view, opened for the member
    /// who asked for it.
    /// </summary>
    View3D = 1,
}
