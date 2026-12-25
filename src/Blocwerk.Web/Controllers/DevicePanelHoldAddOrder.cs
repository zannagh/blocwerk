// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>The order added holds are saved in: as sent, but a hold after the added one it sits on.</summary>
internal static class DevicePanelHoldAddOrder
{
    /// <summary>Puts every hold after its base.</summary>
    /// <param name="added">The added holds, each clientId once.</param>
    /// <returns>The holds in order, or null when some sit on each other in a circle.</returns>
    public static List<DevicePanelHoldAdd>? BasesFirst(IReadOnlyList<DevicePanelHoldAdd> added)
    {
        var byId = added.ToDictionary(h => h.ClientId);
        var placed = new HashSet<Guid>();
        var ordered = new List<DevicePanelHoldAdd>();
        foreach (var hold in added)
        {
            // Down to the wall, a saved hold, or an added one that has its place already.
            var pile = new Stack<DevicePanelHoldAdd>();
            var inPile = new HashSet<Guid>();
            for (var at = hold; at is not null && !placed.Contains(at.ClientId); at = BaseOf(at, byId))
            {
                if (!inPile.Add(at.ClientId))
                {
                    return null;
                }

                pile.Push(at);
            }

            ordered.AddRange(pile);
            placed.UnionWith(inPile);
        }

        return ordered;
    }

    private static DevicePanelHoldAdd? BaseOf(DevicePanelHoldAdd hold, Dictionary<Guid, DevicePanelHoldAdd> byId) =>
        hold.ChosenBase is { } on ? byId.GetValueOrDefault(on) : null;
}
