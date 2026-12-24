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
    /// <summary>A line under the chips where their words need one.</summary>
    public string? Legend { get; init; }

    /// <summary>Its holds are sent only while it is on: the browser says so when it is chosen.</summary>
    public bool OnDemand { get; init; }

    /// <summary>What the walk says while the holds are not known yet; null once they are.</summary>
    public string? Pending { get; init; }

    /// <summary>
    /// What is true of a hold once it was answered, for a highlight that is one question per hold: its walk goes on to the next
    /// hold by itself then. Null: the walk waits for the arrow.
    /// </summary>
    public string? Answered { get; init; }

    /// <summary>How many holds it makes bright when it is chosen; null while that is not known.</summary>
    public int? Count => IsCounted ? Chips.Where(c => !c.StartsOff).Sum(c => c.Count) : null;

    /// <summary>Whether it is known that there is nothing to choose.</summary>
    public bool IsEmpty => IsCounted && Chips.All(c => c.Count == 0);

    private bool IsCounted => Pending is null || Chips.All(c => c.Total is not null);
}
