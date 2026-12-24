// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Components.Shared;

/// <summary>
/// One question the new wall editor can put to the photo, such as "Changes": the holds that answer it stay bright, the rest
/// goes dark. The Layers panel offers it, its chips narrow it, the walk goes through its holds.
/// </summary>
/// <param name="Key">What the scripts call it.</param>
/// <param name="Name">Its name in the Layers panel.</param>
/// <param name="About">The line under the name.</param>
/// <param name="Nothing">That line when there is no hold to show.</param>
/// <param name="Word">What all its holds are, for the walk: "20 holds changed".</param>
/// <param name="Chips">Its chips, in their order. A key is of one highlight only.</param>
public sealed record WallHighlight(string Key, string Name, string About, string Nothing, string Word, IReadOnlyList<WallHighlightChip> Chips)
{
    /// <summary>How many holds it has.</summary>
    public int Count => Chips.Sum(c => c.Holds.Count);
}
