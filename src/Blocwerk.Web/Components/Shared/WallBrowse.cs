// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Web.Components.Shared;

/// <summary>The browser's two lists, "Gyms" and "Home walls": each keeps a route of its own, and the switch on both leads to the other.</summary>
internal static class WallBrowse
{
    /// <summary>The gyms.</summary>
    public const string GymsHref = "/gyms";

    /// <summary>The home walls; the route they always had.</summary>
    public const string HomeWallsHref = "/walls";

    /// <summary>
    /// What /walls lists of the walls a person reads: the walls without a gym, and a gym's wall they are a member of
    /// themselves. Nobody loses a wall they belong to when its gym is hidden; a gym's maintainers, who read every wall
    /// of it without a row, find those through the gym.
    /// </summary>
    public static List<Wall> HomeWalls(IEnumerable<Wall> walls, Guid userId) =>
        walls.Where(w => w.GymId is null || w.OwnerId == userId || w.Members.Any(m => m.UserId == userId)).ToList();
}
