// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using Blocwerk.Core.Roadmap;

namespace Blocwerk.Web.Components.Pages.Landing;

/// <summary>What the roadmap says in words. "today" is the day in UTC.</summary>
internal static class RoadmapWords
{
    /// <summary>The five steps of an item, as visitors read them.</summary>
    public static readonly IReadOnlyList<string> Steps = ["Decided", "Built", "Checked", "Ready", "Out"];

    /// <summary>A day, with its year on request.</summary>
    public static string Date(DateOnly day, bool year = false) =>
        day.ToString(year ? "d MMMM yyyy" : "d MMMM", CultureInfo.InvariantCulture);

    /// <summary>The line under a stop's name. A planned day that is over is never named: it reads "soon".</summary>
    public static string When(RoadmapStop stop, DateOnly today) => stop.Kind switch
    {
        RoadmapStopKind.Out => stop.Day is { } day ? $"out since {Date(day)}" : "out now",
        RoadmapStopKind.Later => "no release yet",
        _ => stop.Day is { } day ? day < today ? "soon" : $"planned for {Date(day)}" : "no date yet",
    };

    /// <summary>How far a coming release is.</summary>
    public static string Count(RoadmapStop stop) =>
        stop.Kind == RoadmapStopKind.Later ? Items(stop.Items.Count)
        : stop.Talk ? "still being discussed"
        : stop.Items.Count == 0 ? "nothing listed yet"
        : $"{stop.Ready} of {stop.Items.Count} ready";

    /// <summary>The sentences over a release's items.</summary>
    public static string About(RoadmapStop stop, DateOnly today)
    {
        var about = stop.About is { Length: > 0 } text ? text[^1] is '.' or '!' or '?' or '…' ? text : text + "." : null;
        var date = stop.Kind != RoadmapStopKind.Coming ? null
            : stop.Day is { } day ? day < today ? "Coming soon." : $"Planned for {Date(day, year: true)}."
            : "No date yet.";
        var maybe = stop.Talk ? "It may change, or not come at all." : null;
        return string.Join(' ', new[] { about, date, maybe }.Where(s => s is not null));
    }

    /// <summary>What step <paramref name="step"/> of an item looks like: "on", "now", "talk" or not reached.</summary>
    public static string Look(RoadmapItem item, int step) =>
        step < item.Done ? "on"
        : step > item.Done ? string.Empty
        : item.Talk ? "talk"
        : item.Busy ? "now"
        : string.Empty;

    /// <summary>The look of a stop's hold.</summary>
    public static string Look(RoadmapStop stop) =>
        stop.Kind == RoadmapStopKind.Out ? "on"
        : stop.Talk ? "talk"
        : stop.Busy ? "now"
        : string.Empty;

    /// <summary>An item's progress, for a screen reader.</summary>
    public static string Progress(RoadmapItem item)
    {
        if (item.Talk)
        {
            return "Progress: still being discussed, nothing decided yet.";
        }

        var next = item.Done >= RoadmapItem.Steps ? string.Empty
            : item.Busy ? $" Current step: {Steps[item.Done]}."
            : " Next step not started.";
        return $"Progress: {item.Done} of 5 steps finished, last one {Steps[item.Done - 1]}.{next}";
    }

    private static string Items(int count) => count == 1 ? "1 item" : $"{count} items";
}
