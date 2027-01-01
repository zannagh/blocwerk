// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;

namespace Blocwerk.Web.Components.Pages.Walls.BoulderPage;

/// <summary>
/// A hold linked across an overlap is one physical hold. For every boulder hold this lights every hold in its link
/// component that sits on a LIVE panel, carrying the same boulder Type/Usage.
/// </summary>
internal sealed class LinkedHoldTwins(IBoulderPageRoute route, IWallPanelService panels, ILogger logger)
{
    /// <summary>
    /// Adds the twins to <paramref name="holdsByPanel"/> and <paramref name="types"/>. A no-op when the wall has no links or
    /// the boulder uses no linked hold, so single-panel boulders keep their exact former behaviour.
    /// </summary>
    public async Task ExpandAsync(
        List<BoulderHoldAtGeneration> onPanels,
        Dictionary<Guid, List<PanelHold>> holdsByPanel,
        List<WallPanelInfo> live,
        Dictionary<Guid, (HoldType Type, HoldUsage Usage)> types)
    {
        if (await ReadLinksAsync() is not { Count: > 0 } links)
        {
            return;
        }

        var twinTypes = TwinTypes(onPanels, links);
        if (twinTypes.Count == 0)
        {
            return;
        }

        var located = await LocateAsync(twinTypes, live);
        Add(twinTypes, located, holdsByPanel, types);
    }

    private static void Add(
        Dictionary<Guid, (HoldType Type, HoldUsage Usage)> twinTypes,
        Dictionary<Guid, (Guid PanelId, PanelHold Hold)> located,
        Dictionary<Guid, List<PanelHold>> holdsByPanel,
        Dictionary<Guid, (HoldType Type, HoldUsage Usage)> types)
    {
        foreach (var (twinId, type) in twinTypes)
        {
            if (!located.TryGetValue(twinId, out var loc))
            {
                // Linked to a hold that no longer sits on a live panel (removed or off-generation).
                continue;
            }

            if (!holdsByPanel.TryGetValue(loc.PanelId, out var list))
            {
                list = [];
                holdsByPanel[loc.PanelId] = list;
            }

            if (list.All(h => h.Id != twinId))
            {
                list.Add(loc.Hold);
            }

            types[twinId] = type;
        }
    }

    // Each twin (a component member that is not itself one of the boulder's own holds) gets the boulder Type/Usage of the
    // most prominent source hold reaching it: Top > Start > Normal (the higher HoldType value wins).
    private static Dictionary<Guid, (HoldType Type, HoldUsage Usage)> TwinTypes(
        List<BoulderHoldAtGeneration> onPanels, List<HoldLinkPair> links)
    {
        var adjacency = Adjacency(links);
        var sourceIds = onPanels.Select(bh => bh.HoldId).ToHashSet();
        var twinTypes = new Dictionary<Guid, (HoldType Type, HoldUsage Usage)>();
        foreach (var bh in onPanels)
        {
            foreach (var member in ConnectedComponent(adjacency, bh.HoldId))
            {
                if (sourceIds.Contains(member))
                {
                    continue;
                }

                if (!twinTypes.TryGetValue(member, out var existing) || (int)bh.Type > (int)existing.Type)
                {
                    twinTypes[member] = (bh.Type, bh.Usage);
                }
            }
        }

        return twinTypes;
    }

    private static Dictionary<Guid, List<Guid>> Adjacency(List<HoldLinkPair> links)
    {
        var adjacency = new Dictionary<Guid, List<Guid>>();
        void Link(Guid a, Guid b)
        {
            if (!adjacency.TryGetValue(a, out var list))
            {
                list = [];
                adjacency[a] = list;
            }

            list.Add(b);
        }

        foreach (var pair in links)
        {
            Link(pair.HoldAId, pair.HoldBId);
            Link(pair.HoldBId, pair.HoldAId);
        }

        return adjacency;
    }

    // All hold ids reachable from start through the link graph (including the start), so a hold and every twin across a
    // chain of panels share a component.
    private static IEnumerable<Guid> ConnectedComponent(Dictionary<Guid, List<Guid>> adjacency, Guid start)
    {
        var seen = new HashSet<Guid> { start };
        var queue = new Queue<Guid>();
        queue.Enqueue(start);
        while (queue.Count > 0)
        {
            var current = queue.Dequeue();
            if (!adjacency.TryGetValue(current, out var neighbours))
            {
                continue;
            }

            foreach (var neighbour in neighbours)
            {
                if (seen.Add(neighbour))
                {
                    queue.Enqueue(neighbour);
                }
            }
        }

        return seen;
    }

    private async Task<List<HoldLinkPair>?> ReadLinksAsync()
    {
        try
        {
            return route.Guest?.Links ?? [.. await panels.GetHoldLinksAsync(route.WallId)];
        }
        catch (Exception ex)
        {
            logger.LogFailedRead(ex, "linked holds", route);
            return null;
        }
    }

    // Twins are separate Hold rows on other panels; read live-panel holds to find their positions. Stop once every twin is
    // located so we never read more panels than needed.
    private async Task<Dictionary<Guid, (Guid PanelId, PanelHold Hold)>> LocateAsync(
        Dictionary<Guid, (HoldType Type, HoldUsage Usage)> twinTypes, List<WallPanelInfo> live)
    {
        var located = new Dictionary<Guid, (Guid PanelId, PanelHold Hold)>();
        foreach (var panel in live)
        {
            IReadOnlyList<PanelHold> panelHolds;
            try
            {
                panelHolds = route.Guest?.OnPanel(panel.Id) ?? await panels.GetPanelHoldsAsync(route.WallId, panel.Id, false);
            }
            catch (Exception ex)
            {
                logger.LogFailedRead(ex, "panel holds", route);
                continue;
            }

            foreach (var hold in panelHolds)
            {
                if (twinTypes.ContainsKey(hold.Id) && !located.ContainsKey(hold.Id))
                {
                    located[hold.Id] = (panel.Id, hold);
                }
            }

            if (located.Count == twinTypes.Count)
            {
                break;
            }
        }

        return located;
    }
}
