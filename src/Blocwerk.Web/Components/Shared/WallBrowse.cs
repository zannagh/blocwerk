// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Shared;

/// <summary>The browser's two lists, "Gyms" and "Home walls": each keeps a route of its own, and the switch on both leads to the other.</summary>
internal static class WallBrowse
{
    /// <summary>The gyms.</summary>
    public const string GymsHref = "/gyms";

    /// <summary>The home walls; the route they always had.</summary>
    public const string HomeWallsHref = "/walls";
}
