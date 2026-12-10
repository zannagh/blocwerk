// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Documents;
using Blocwerk.Core.Refresh;

namespace Blocwerk.Shared.Ui.Inventory;

/// <summary>Where an inventory group's holds are: how many on each panel, named by its grid position.</summary>
internal static class HoldInventoryPanels
{
    /// <summary>The name for holds that are on no panel's photo (a virtual hold on a wall of panels).</summary>
    public const string OffThePhotos = "Not on a photo";

    /// <summary>
    /// The panel name of a hold's panel id, or null when a wall has fewer than two panels (one photo needs no "where").
    /// </summary>
    /// <param name="panels">The wall's live panels.</param>
    /// <returns>The namer, or null.</returns>
    public static Func<Guid?, string>? Namer(IReadOnlyList<WallDocumentPanel>? panels)
    {
        if (panels is not { Count: > 1 })
        {
            return null;
        }

        var names = panels.ToDictionary(p => p.Id, p => PanelPositionName.Describe(p.Col, p.Row));
        return id => id is { } panel && names.TryGetValue(panel, out var name) ? name : OffThePhotos;
    }

    /// <summary>How many of <paramref name="holds"/> are on each panel, most first; none without a namer.</summary>
    /// <param name="holds">The group's holds.</param>
    /// <param name="namer">The panel namer (<see cref="Namer"/>).</param>
    /// <returns>The counts.</returns>
    public static IReadOnlyList<HoldInventoryPanelCount> Count(IEnumerable<HoldsDocumentHold> holds, Func<Guid?, string>? namer) =>
        namer is null
            ? []
            : holds.GroupBy(h => namer(h.PanelId))
                .Select(g => new HoldInventoryPanelCount(g.Key, g.Count()))
                .OrderByDescending(c => c.Count)
                .ThenBy(c => c.Panel, StringComparer.Ordinal)
                .ToList();
}
