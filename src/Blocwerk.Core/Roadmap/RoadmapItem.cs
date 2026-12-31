// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Roadmap;

/// <summary>One issue as a line of the roadmap. All text is plain text, to be shown encoded.</summary>
/// <param name="Number">The issue's number; its link is built from this alone.</param>
/// <param name="Title">The title without its prefix.</param>
/// <param name="Area">The form's Area.</param>
/// <param name="Summary">The form's Summary.</param>
/// <param name="Now">The form's Now, or null when empty.</param>
/// <param name="Done">How many of the five steps are finished, counted from the first.</param>
/// <param name="Milestone">The milestone's title, or null without one.</param>
/// <param name="UpdatedAt">When the issue last changed.</param>
public sealed record RoadmapItem(
    int Number,
    string Title,
    string Area,
    string Summary,
    string? Now,
    int Done,
    string? Milestone,
    DateTimeOffset? UpdatedAt)
{
    /// <summary>The number of steps an issue goes through.</summary>
    public const int Steps = 5;

    /// <summary>Gets whether no step is finished: nothing is decided yet.</summary>
    public bool Talk => Done == 0;

    /// <summary>Gets whether the next step is being worked on: that needs a Now line, or a step after the first one finished.</summary>
    public bool Busy => Done is > 0 and < Steps && (Now is not null || Done > 1);
}
