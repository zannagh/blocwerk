// <copyright file="PanelLinkOverview.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using System.Globalization;
using Blocwerk.Core.Entities;
using Blocwerk.Core.HoldLinks;
using Blocwerk.Core.Services;

namespace Blocwerk.Web.Components.Shared;

/// <summary>
/// How the linking tool and the wall page show the link state of holds. In the tool: blue (the default) not linked,
/// green linked, red linked to more than one hold of the other photo; not by colour alone, since every linked hold
/// carries a mark and a double is dashed. Colours are theme tokens, so light and dark mode both work.
/// </summary>
public static class PanelLinkOverview
{
    /// <summary>The outline of a linked hold.</summary>
    public const string LinkedColor = "var(--status-success)";

    /// <summary>The outline of a hold linked to more than one hold of the other photo.</summary>
    public const string DoubleColor = "var(--status-danger)";

    /// <summary>The mark of a linked hold whose links all go to photos other than the one shown next to it.</summary>
    public const string LinkedElsewhereMark = "↗";

    /// <summary>The holds of the two shown photos linked to more than one hold of the other one.</summary>
    /// <param name="left">The left photo's holds.</param>
    /// <param name="leftPanel">The left photo.</param>
    /// <param name="right">The right photo's holds.</param>
    /// <param name="rightPanel">The right photo.</param>
    /// <param name="links">The wall's links.</param>
    /// <returns>The holds.</returns>
    public static HashSet<Guid> Doubles(
        IReadOnlyList<PanelHold> left, Guid leftPanel, IReadOnlyList<PanelHold> right, Guid rightPanel, IReadOnlyList<HoldLinkPair> links)
    {
        var panelOf = left.Select(h => (h.Id, Panel: leftPanel))
            .Concat(right.Select(h => (h.Id, Panel: rightPanel)))
            .GroupBy(x => x.Id)
            .ToDictionary(g => g.Key, g => g.First().Panel);
        return HoldLinkDoubles.Find(links, panelOf);
    }

    /// <summary>The outline colour of each linked hold of one photo; null when none is linked.</summary>
    /// <param name="holds">The photo's holds.</param>
    /// <param name="links">The wall's links.</param>
    /// <param name="doubles">The doubles (<see cref="Doubles"/>).</param>
    /// <returns>Hold id → colour.</returns>
    public static IReadOnlyDictionary<Guid, string>? Colors(IReadOnlyList<PanelHold> holds, IReadOnlyList<HoldLinkPair> links, IReadOnlySet<Guid> doubles)
    {
        var linked = Linked(links);
        var map = holds.Where(h => linked.Contains(h.Id))
            .ToDictionary(h => h.Id, h => doubles.Contains(h.Id) ? DoubleColor : LinkedColor);
        return map.Count == 0 ? null : map;
    }

    /// <summary>
    /// The mark of each linked hold of one photo: how many holds of the other shown photo it is linked to, or
    /// <see cref="LinkedElsewhereMark"/> when its links go to other photos only. Null when none is linked.
    /// </summary>
    /// <param name="holds">The photo's holds.</param>
    /// <param name="other">The holds of the photo shown next to it.</param>
    /// <param name="links">The wall's links.</param>
    /// <returns>Hold id → mark.</returns>
    public static IReadOnlyDictionary<Guid, string>? Marks(IReadOnlyList<PanelHold> holds, IReadOnlyList<PanelHold> other, IReadOnlyList<HoldLinkPair> links)
    {
        var linked = Linked(links);
        var otherIds = other.Select(h => h.Id).ToHashSet();
        var map = new Dictionary<Guid, string>();
        foreach (var h in holds.Where(h => linked.Contains(h.Id)))
        {
            var count = links.Count(l => (l.HoldAId == h.Id && otherIds.Contains(l.HoldBId)) || (l.HoldBId == h.Id && otherIds.Contains(l.HoldAId)));
            map[h.Id] = count > 0 ? count.ToString(CultureInfo.InvariantCulture) : LinkedElsewhereMark;
        }

        return map.Count == 0 ? null : map;
    }

    /// <summary>
    /// The wall page's repair count: live holds (each live panel's own generation) linked to more than one hold of one
    /// other photo. Zero for a viewer who cannot edit holds, or a wall with fewer than two live panels.
    /// </summary>
    /// <param name="canEditHolds">The viewer may edit holds (the card is for editors only).</param>
    /// <param name="livePanels">The wall's live panels.</param>
    /// <param name="holds">The wall's holds as the page holds them.</param>
    /// <param name="links">The wall's links.</param>
    /// <returns>The count.</returns>
    public static int WallDoubles(bool canEditHolds, IReadOnlyList<WallPanelInfo> livePanels, IReadOnlyList<Hold> holds, IReadOnlyList<HoldLinkPair> links)
    {
        if (!canEditHolds || livePanels.Count < 2)
        {
            return 0;
        }

        return HoldLinkDoubles.Find(links, LivePanelOf(livePanels, holds)).Count;
    }

    /// <summary>Each live hold's panel: a hold on a live panel, at that panel's own generation.</summary>
    /// <param name="livePanels">The wall's live panels.</param>
    /// <param name="holds">The wall's holds.</param>
    /// <returns>Hold id → panel id.</returns>
    public static Dictionary<Guid, Guid> LivePanelOf(IReadOnlyList<WallPanelInfo> livePanels, IReadOnlyList<Hold> holds)
    {
        var panelGeneration = livePanels.ToDictionary(p => p.Id, p => p.Generation);
        return holds
            .Where(h => h.WallPanelId is { } panelId && panelGeneration.TryGetValue(panelId, out var generation) && h.Generation == generation)
            .ToDictionary(h => h.Id, h => h.WallPanelId!.Value);
    }

    private static HashSet<Guid> Linked(IReadOnlyList<HoldLinkPair> links) => links.SelectMany(l => new[] { l.HoldAId, l.HoldBId }).ToHashSet();
}
