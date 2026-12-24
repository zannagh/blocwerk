// <copyright file="HoldStackOrder.cs" company="Blocwerk">
// Copyright (c) Blocwerk. All rights reserved.
// </copyright>

namespace Blocwerk.Core.HoldStacks;

/// <summary>
/// The order of stacked holds, from "hold id to the id of the hold it sits on": which hold is in front (drawn last,
/// tapped first), what sits on a hold and what it sits on. A base that is not among the holds reads as no base, and a
/// chain is followed for at most as many steps as there are holds, so bad data can never hang a page. Pure.
/// </summary>
public static class HoldStackOrder
{
    /// <summary>The holds a hold sits on, nearest first.</summary>
    /// <param name="on">Hold id to its base's id.</param>
    /// <param name="id">The hold.</param>
    /// <returns>Its base, that hold's base, and so on.</returns>
    public static List<Guid> Below(IReadOnlyDictionary<Guid, Guid?> on, Guid id)
    {
        var chain = new List<Guid>();
        var seen = new HashSet<Guid> { id };
        while (on.TryGetValue(id, out var next) && next is { } lower && on.ContainsKey(lower) && seen.Add(lower))
        {
            chain.Add(lower);
            id = lower;
        }

        return chain;
    }

    /// <summary>Everything that sits on a hold, at any depth.</summary>
    /// <param name="on">Hold id to its base's id.</param>
    /// <param name="id">The hold.</param>
    /// <returns>The ids, in the order of <paramref name="on"/>.</returns>
    public static List<Guid> Above(IReadOnlyDictionary<Guid, Guid?> on, Guid id) =>
        [.. on.Keys.Where(other => other != id && Below(on, other).Contains(id))];

    /// <summary>Whether putting <paramref name="upper"/> on <paramref name="lower"/> would make a chain loop.</summary>
    /// <param name="on">Hold id to its base's id, as it is now.</param>
    /// <param name="upper">The hold to put on top.</param>
    /// <param name="lower">Its new base.</param>
    /// <returns>True for a hold on itself, or on something that already sits on it.</returns>
    public static bool WouldLoop(IReadOnlyDictionary<Guid, Guid?> on, Guid upper, Guid lower) =>
        upper == lower || Below(on, lower).Contains(upper);

    /// <summary>
    /// The holds of one photo, larger ones first, so that a small hold is never out of reach under a large one; a base
    /// comes before what sits on it, whatever their sizes. Two of one size go by id: every read draws them the same.
    /// </summary>
    /// <typeparam name="T">A hold.</typeparam>
    /// <param name="holds">The holds of one photo.</param>
    /// <param name="id">A hold's id.</param>
    /// <param name="stackedOn">The id of the hold it sits on.</param>
    /// <param name="size">How large it is (<see cref="HoldBoxArea"/>).</param>
    /// <returns>The holds back to front.</returns>
    public static List<T> BackToFront<T>(IEnumerable<T> holds, Func<T, Guid> id, Func<T, Guid?> stackedOn, Func<T, double> size)
    {
        var bySize = holds.Select(h => (Hold: h, Size: size(h))).OrderByDescending(e => e.Size).ThenBy(e => id(e.Hold)).Select(e => e.Hold).ToList();
        if (!bySize.Any(h => stackedOn(h) is not null))
        {
            return bySize;
        }

        var on = new Dictionary<Guid, Guid?>();
        foreach (var hold in bySize)
        {
            on[id(hold)] = stackedOn(hold);
        }

        var byId = bySize.ToLookup(id);
        var placed = new HashSet<Guid>();
        var order = new List<T>(bySize.Count);
        foreach (var next in bySize.Select(id))
        {
            foreach (var hold in Enumerable.Reverse(Below(on, next)).Append(next).Where(placed.Add))
            {
                order.AddRange(byId[hold]);
            }
        }

        return order;
    }
}
