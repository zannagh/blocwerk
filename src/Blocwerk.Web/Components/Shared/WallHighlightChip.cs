// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Shared;

/// <summary>One kind of hold under a highlight: a button with its count, and how such a hold is drawn.</summary>
/// <param name="Key">What the scripts and the css call it.</param>
/// <param name="Name">The word on the button.</param>
/// <param name="Word">What its holds are, for the walk: "3 holds not found".</param>
/// <param name="Says">The walk's line about one of them, where the hold has no note of its own.</param>
/// <param name="Look">How it is drawn, on the photo and on the button.</param>
/// <param name="Holds">The holds.</param>
public sealed record WallHighlightChip(string Key, string Name, string Word, string Says, WallHighlightLook Look, IReadOnlyList<Guid> Holds)
{
    /// <summary>Its holds stay dark, with their outline only, until the chip is pressed.</summary>
    public bool StartsOff { get; init; }

    /// <summary>How many holds it has, where that is known before they are sent.</summary>
    public int? Total { get; init; }

    /// <summary>How many holds it has, as far as is known.</summary>
    public int Count => Total ?? Holds.Count;

    /// <summary>A number per hold, in the order of <see cref="Holds"/>: written on the hold where it fits, and for "{0}" in <see cref="Says"/>.</summary>
    public IReadOnlyList<int>? Numbers { get; init; }
}
