// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Pages.Walls;

/// <summary>
/// What somebody is told and confirms before a wall goes public. One text for both ways there: making a wall public
/// (<see cref="PublicWallCard"/>) and adding a wall to a gym (<see cref="WallCreate"/>).
/// </summary>
public static class PublicWallPoints
{
    /// <summary>What anyone can read, comments and climbs included, and the scan.</summary>
    public const string VisitorsSee =
        "Anyone can read the wall's name, description, photos, holds and published boulders without an account, and also "
        + "the comments and what people set and climbed. "
        + "Visitors can also open the wall's 3D scan if one is available, and it can show more of the room than the cropped photo.";

    /// <summary>Under which name the members appear.</summary>
    public const string MembersKnow =
        "The members know. They are named only if their own account allows it; everyone else appears under a made-up "
        + "name, with the text of their comments, or not at all if they chose that.";
}
