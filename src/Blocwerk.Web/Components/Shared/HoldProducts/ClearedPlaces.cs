// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Shared.HoldProducts;

/// <summary>What a product change took away from holds: how many of them, and which of the two choices.</summary>
public readonly record struct ClearedPlaces(int Holds, bool Mount, bool Member)
{
    /// <summary>A sentence for the reader, or null when nothing was cleared.</summary>
    public string? Said => Holds == 0
        ? null
        : (Mount, Member) switch
        {
            (true, true) => $"The mount and the hold of the set that were chosen are no longer possible, so they were cleared on {On}.",
            (true, false) => $"The mount that was chosen is no longer possible for this product, so it was cleared on {On}.",
            _ => $"The hold of the set that was chosen is no longer part of it, so it was cleared on {On}.",
        };

    private string On => Holds == 1 ? "1 hold" : $"{Holds} holds";
}
