// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Services;

namespace Blocwerk.Web.Components.Pages.Walls;

/// <summary>The photo a boulder's page opens on.</summary>
public static class BoulderStartPanel
{
    /// <summary>
    /// The panel with the most of the boulder's holds. Between equals the place decides, left to right, then bottom to top,
    /// so the same boulder always opens on the same photo.
    /// </summary>
    /// <param name="panels">The panels shown.</param>
    /// <param name="holdsOn">How many of the boulder's holds a panel carries, by panel id.</param>
    /// <returns>The panel, or null when none carries a hold.</returns>
    public static WallPanelInfo? Of(IEnumerable<WallPanelInfo> panels, Func<Guid, int> holdsOn) => panels
        .Where(p => holdsOn(p.Id) > 0)
        .OrderByDescending(p => holdsOn(p.Id))
        .ThenBy(p => p.Col)
        .ThenByDescending(p => p.Row)
        .FirstOrDefault();
}
