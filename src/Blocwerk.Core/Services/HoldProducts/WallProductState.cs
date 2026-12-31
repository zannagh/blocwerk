// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Services.HoldProducts;

/// <summary>What a wall's version said before an edit, compared by content: saving what is there changes nothing.</summary>
internal sealed record WallProductState(
    WallProductFields Changed, string? Name, string? BuyUrl, byte[]? Image, HoldMounts Mounts,
    IReadOnlyList<HoldSetMember> SetMembers, IReadOnlyList<HoldPrice> Prices)
{
    public static WallProductState Of(WallHoldProduct own) =>
        new(own.Changed, own.Name, own.BuyUrl, own.Image, own.Mounts, [.. own.SetMembers ?? []], [.. own.Prices ?? []]);

    public bool SameAs(WallHoldProduct own) =>
        (Changed, Name, BuyUrl, Mounts) == (own.Changed, own.Name, own.BuyUrl, own.Mounts)
        && (Image ?? []).AsSpan().SequenceEqual(own.Image ?? [])
        && SetMembers.SequenceEqual(own.SetMembers ?? [])
        && Prices.SequenceEqual(own.Prices ?? []);
}
