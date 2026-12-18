// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Public;

/// <summary>
/// What the owner confirms before a wall goes public. Each point is a statement the owner ticks; the wall is made public
/// only with all three, and the server checks them again (the page's own check is a convenience).
/// </summary>
/// <param name="VisitorsSeeTheWall">Anyone can read the wall's name, description, photos, holds and published boulders without an account.</param>
/// <param name="PhotosLookedOver">The owner looked over the wall's photos: no person, face or private room is in them.</param>
/// <param name="SettersAgreed">The setters know; a setter is named only if their own account allows it.</param>
public sealed record PublicWallChecklist(bool VisitorsSeeTheWall, bool PhotosLookedOver, bool SettersAgreed)
{
    /// <summary>Gets a value indicating whether every point is confirmed.</summary>
    public bool IsComplete => VisitorsSeeTheWall && PhotosLookedOver && SettersAgreed;
}
