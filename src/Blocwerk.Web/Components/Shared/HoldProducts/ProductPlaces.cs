// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;
using Blocwerk.Core.Services.HoldProducts;

namespace Blocwerk.Web.Components.Shared.HoldProducts;

/// <summary>
/// The mount and the hold of a set chosen for holds, checked against their product as it is now. A choice that is no
/// longer possible would keep its hold from being saved.
/// </summary>
public static class ProductPlaces
{
    public static bool MountImpossible(Hold hold, HoldProductView product) =>
        hold.HoldProductId == product.Id && hold.Mount is { } chosen && product.Mounts != HoldMounts.None && (chosen & ~product.Mounts) != 0;

    public static bool MemberImpossible(Hold hold, HoldProductView product) =>
        hold.HoldProductId == product.Id && hold.SetMemberId is { } which && product.SetMembers.All(m => m.Id != which);

    public static IReadOnlyList<Hold> Stale(IEnumerable<Hold> holds, HoldProductView product) =>
        [.. holds.Where(h => MountImpossible(h, product) || MemberImpossible(h, product))];

    /// <summary>Takes the impossible choices from <paramref name="stale"/> and says what that was.</summary>
    public static ClearedPlaces Clear(IReadOnlyList<Hold> stale, HoldProductView product)
    {
        var cleared = new ClearedPlaces(
            stale.Count,
            stale.Any(h => MountImpossible(h, product)),
            stale.Any(h => MemberImpossible(h, product)));
        foreach (var hold in stale)
        {
            hold.Mount = MountImpossible(hold, product) ? null : hold.Mount;
            hold.SetMemberId = MemberImpossible(hold, product) ? null : hold.SetMemberId;
        }

        return cleared;
    }
}
