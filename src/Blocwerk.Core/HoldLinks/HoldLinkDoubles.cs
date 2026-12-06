// <copyright file="HoldLinkDoubles.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

using Blocwerk.Core.Services;

namespace Blocwerk.Core.HoldLinks;

/// <summary>
/// Finds the holds that break the one-link-per-photo rule: linked to more than one hold of one other panel photo. New
/// links can no longer do that, but links from before the rule can; a boulder on such a hold picks up all of them, so
/// the wall page asks for a repair and the linking tool shows them in red.
/// </summary>
public static class HoldLinkDoubles
{
    /// <summary>The holds linked to two or more holds of one other panel photo.</summary>
    /// <param name="links">The links to look at.</param>
    /// <param name="panelOf">Each hold's panel photo; links to a hold without one are left out.</param>
    /// <returns>The holds, each once.</returns>
    public static HashSet<Guid> Find(IEnumerable<HoldLinkPair> links, IReadOnlyDictionary<Guid, Guid> panelOf)
    {
        var partners = new Dictionary<(Guid Hold, Guid Panel), HashSet<Guid>>();
        foreach (var link in links)
        {
            Add(partners, panelOf, link.HoldAId, link.HoldBId);
            Add(partners, panelOf, link.HoldBId, link.HoldAId);
        }

        return partners.Where(p => p.Value.Count > 1).Select(p => p.Key.Hold).ToHashSet();
    }

    private static void Add(Dictionary<(Guid Hold, Guid Panel), HashSet<Guid>> partners, IReadOnlyDictionary<Guid, Guid> panelOf, Guid hold, Guid other)
    {
        if (!panelOf.ContainsKey(hold) || !panelOf.TryGetValue(other, out var panel))
        {
            return;
        }

        if (!partners.TryGetValue((hold, panel), out var set))
        {
            partners[(hold, panel)] = set = [];
        }

        set.Add(other);
    }
}
