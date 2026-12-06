// <copyright file="HoldLinkClash.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Data;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.HoldLinks;

/// <summary>
/// The one-link-per-panel rule: a hold is the same physical hold as at most ONE hold on any other panel photo. A
/// second link from a hold to another hold on the same other panel would make a boulder on one photo pick up two
/// holds on the other, so every path that creates a link asks here first. Links that broke the rule before it
/// existed are left as they are.
/// </summary>
internal static class HoldLinkClash
{
    /// <summary>
    /// The link that already ties <paramref name="a"/> or <paramref name="b"/> to another hold on the other one's
    /// panel, or null when the pair may be linked. The pair itself never clashes with its own link.
    /// </summary>
    /// <param name="links">The links to check against.</param>
    /// <param name="panelOf">Each hold's panel photo; a hold without one never clashes.</param>
    /// <param name="a">One hold of the new link.</param>
    /// <param name="b">The other hold.</param>
    /// <returns>The clashing link, or null.</returns>
    public static (Guid A, Guid B)? Find(
        IEnumerable<(Guid A, Guid B)> links, IReadOnlyDictionary<Guid, Guid> panelOf, Guid a, Guid b)
    {
        if (!panelOf.TryGetValue(a, out var panelA) || !panelOf.TryGetValue(b, out var panelB))
        {
            return null;
        }

        foreach (var (x, y) in links)
        {
            if ((x == a && y == b) || (x == b && y == a))
            {
                continue;
            }

            if (Ties(x, y, a, panelB, panelOf) || Ties(y, x, a, panelB, panelOf)
                || Ties(x, y, b, panelA, panelOf) || Ties(y, x, b, panelA, panelOf))
            {
                return (x, y);
            }
        }

        return null;
    }

    /// <summary>
    /// True when one panel's confirmed links pair a hold with two different holds. All new holds of the set sit on one
    /// panel and all their partners on the other, so that is always a second link to one photo.
    /// </summary>
    /// <param name="links">One panel's confirmed links.</param>
    /// <returns>True when a hold is paired twice.</returns>
    public static bool PairsAHoldTwice(IReadOnlyCollection<ConfirmedLink> links) =>
        links.GroupBy(l => l.NeighborHoldId).Any(g => g.Select(l => l.NewHoldId).Distinct().Count() > 1)
        || links.GroupBy(l => l.NewHoldId).Any(g => g.Select(l => l.NeighborHoldId).Distinct().Count() > 1);

    /// <summary>The panel photo of each of <paramref name="holdIds"/> that has one: tracked rows first, the rest read.</summary>
    /// <param name="db">The context; rows it tracks (a promote's pending holds) win over the database.</param>
    /// <param name="holdIds">The holds.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>Hold id → panel id.</returns>
    public static async Task<Dictionary<Guid, Guid>> PanelsAsync(BlocwerkDbContext db, IEnumerable<Guid> holdIds, CancellationToken ct = default)
    {
        var wanted = holdIds.ToHashSet();
        var panels = new Dictionary<Guid, Guid>();
        foreach (var hold in db.Holds.Local.Where(h => wanted.Contains(h.Id)))
        {
            if (hold.WallPanelId is { } panel)
            {
                panels[hold.Id] = panel;
            }

            wanted.Remove(hold.Id);
        }

        var read = await db.Holds.AsNoTracking()
            .Where(h => wanted.Contains(h.Id) && h.WallPanelId != null)
            .Select(h => new { h.Id, h.WallPanelId })
            .ToListAsync(ct);
        foreach (var hold in read)
        {
            panels[hold.Id] = hold.WallPanelId!.Value;
        }

        return panels;
    }

    private static bool Ties(Guid end, Guid other, Guid hold, Guid panel, IReadOnlyDictionary<Guid, Guid> panelOf) =>
        end == hold && panelOf.TryGetValue(other, out var otherPanel) && otherPanel == panel;
}
