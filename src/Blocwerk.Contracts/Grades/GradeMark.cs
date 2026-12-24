// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Helpers;

/// <summary>The mark on a disputed grade: a bubble on the grade label, and the one sentence a screen reader reads instead.</summary>
/// <param name="Bubble">"6C?", or "?".</param>
/// <param name="Spoken">The label and its bubble as one sentence.</param>
public sealed record GradeMark(string Bubble, string Spoken)
{
    /// <summary>The mark on one grade.</summary>
    /// <param name="shown">The label the bubble sits on.</param>
    /// <param name="countsAs">The label it counts as now, in the reader's scale; null when that reads like the set grade.</param>
    /// <returns>The mark.</returns>
    public static GradeMark Exact(string shown, string? countsAs) => countsAs is null
        ? new GradeMark("?", $"Grade {shown}, disputed, still counts as {shown}")
        : new GradeMark($"{countsAs}?", $"Grade {shown}, disputed, counts as about {countsAs} for now");

    /// <summary>The mark on a label that stands for several grades: a circuit's, or a parent's with its variants.</summary>
    /// <param name="shown">The label, "6A–6C" or one grade.</param>
    /// <returns>The mark.</returns>
    public static GradeMark OneOfSeveral(string shown) =>
        new("?", $"Grade {shown.Replace("–", " to ")}, one of its grades is disputed");
}
