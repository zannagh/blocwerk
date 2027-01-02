// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Directions;

/// <summary>Where the direction that counts comes from.</summary>
public enum DirectionSource
{
    /// <summary>There is none.</summary>
    None,

    /// <summary>The 3D shape, turned as the hold is.</summary>
    Scan,

    /// <summary>The arrow stored on the wall's hold.</summary>
    Wall,
}
