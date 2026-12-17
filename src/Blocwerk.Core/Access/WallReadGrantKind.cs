// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Access;

/// <summary>How a request may read a wall.</summary>
public enum WallReadGrantKind
{
    /// <summary>It may not.</summary>
    None,

    /// <summary>The caller is a member of the wall (the wall query filter decides).</summary>
    Member,

    /// <summary>The caller holds the wall's share token.</summary>
    ShareToken,

    /// <summary>A resting kiosk tablet on its own wall.</summary>
    Kiosk,

    /// <summary>A visitor with a one-time link, on the wall that link names.</summary>
    Visitor,

    /// <summary>A reader of a public wall. Nothing issues this yet.</summary>
    Public,
}
