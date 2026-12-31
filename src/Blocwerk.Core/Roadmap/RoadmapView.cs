// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using System.Text.RegularExpressions;
using Blocwerk.Core.WhatsNew;

namespace Blocwerk.Core.Roadmap;

/// <summary>The roadmap as the page shows it: the two lanes and their releases.</summary>
/// <param name="Lanes">Website, then app.</param>
public sealed partial record RoadmapView(IReadOnlyList<RoadmapLane> Lanes)
{
    private const string Website = "Website";
    private const string App = "App";
    private const string PhoneArea = "iPhone app";

    /// <summary>Gets every stop of both lanes.</summary>
    public IEnumerable<RoadmapStop> Stops => Lanes.SelectMany(l => l.Stops);

    /// <summary>Gets whether no release is coming and nothing waits for one.</summary>
    public bool NothingPlanned => Stops.All(s => s.Kind == RoadmapStopKind.Out);

    /// <summary>The lane a milestone's title names, "Website" or "App", or null for neither.</summary>
    public static string? LaneOf(string milestone) =>
        milestone.StartsWith(Website + " ", StringComparison.Ordinal) ? Website
        : milestone.StartsWith(App + " ", StringComparison.Ordinal) ? App
        : null;

    /// <summary>Lays out the lanes.</summary>
    /// <param name="data">Issues and milestones.</param>
    /// <param name="releases">The releases, newest first: the first full one is the website that is out.</param>
    /// <returns>The view.</returns>
    public static RoadmapView Of(RoadmapData data, IReadOnlyList<ReleaseNote> releases)
    {
        var website = Lane(data, Website, Website, WebsiteOut(releases));
        var app = Lane(data, App, PhoneArea, AppOut(data));
        return new RoadmapView([website, app]);
    }

    /// <summary>The stop the address asks for, else the next website release, else the first stop; null when there is none.</summary>
    /// <param name="id">What the address says.</param>
    /// <returns>The stop.</returns>
    public RoadmapStop? Chosen(string? id) =>
        Stops.FirstOrDefault(s => s.Id == id)
        ?? Lanes[0].Stops.FirstOrDefault(s => s.Kind == RoadmapStopKind.Coming)
        ?? Stops.FirstOrDefault();

    private static RoadmapLane Lane(RoadmapData data, string word, string title, RoadmapStop? outNow)
    {
        var stops = new List<RoadmapStop>();
        if (outNow is not null)
        {
            stops.Add(outNow);
        }

        stops.AddRange(data.Milestones
            .Where(m => !m.Closed && LaneOf(m.Title) == word)
            .OrderBy(m => VersionOf(m.Title[word.Length..]))
            .Select(m => new RoadmapStop(
                IdOf(word, m.Title[word.Length..]),
                m.Title[word.Length..].Trim(),
                m.Title,
                RoadmapStopKind.Coming,
                m.About,
                m.Due,
                Sorted(data.Items.Where(i => i.Milestone == m.Title)),
                [])));

        // A finished item without a release is neither planned nor listed as out.
        var later = Sorted(data.Items.Where(i => i.Milestone is null && i.Done < RoadmapItem.Steps && (i.Area == PhoneArea) == (word == App)));
        if (later.Count > 0)
        {
            stops.Add(new RoadmapStop(
                IdOf(word, "later"), "Later", $"{title}, later", RoadmapStopKind.Later, "Not part of a release yet.", null, later, []));
        }

        return new RoadmapLane(title, stops);
    }

    private static List<RoadmapItem> Sorted(IEnumerable<RoadmapItem> items) =>
        items.OrderByDescending(i => i.Done).ThenByDescending(i => i.Busy).ThenBy(i => i.Number).ToList();

    private static RoadmapStop? WebsiteOut(IReadOnlyList<ReleaseNote> releases)
    {
        var release = releases.FirstOrDefault(r => !r.IsPrerelease);
        if (release is null)
        {
            return null;
        }

        var name = ReleaseVersion.Normalize(release.Tag);
        // What is for people who run a server is no news for a visitor.
        var notes = ListEntry().Matches(Operators().Replace(release.BodyHtml, string.Empty))
            .Select(m => RoadmapText.Line(WebUtility.HtmlDecode(Tag().Replace(m.Groups["text"].Value, string.Empty)), 300))
            .OfType<string>()
            .Take(8)
            .ToList();
        DateOnly? day = release.PublishedAt is { } at ? DateOnly.FromDateTime(at.UtcDateTime) : null;
        return new RoadmapStop(IdOf(Website, name), name, $"{Website} {name}", RoadmapStopKind.Out, null, day, [], notes);
    }

    private static RoadmapStop? AppOut(RoadmapData data)
    {
        var last = data.Milestones
            .Where(m => m.Closed && LaneOf(m.Title) == App)
            .MaxBy(m => VersionOf(m.Title[App.Length..]));
        if (last is null)
        {
            return null;
        }

        var name = last.Title[App.Length..].Trim();
        // A milestone can be closed with work still open in it: that did not come out.
        var notes = Sorted(data.Items.Where(i => i.Milestone == last.Title && i.Done == RoadmapItem.Steps)).Select(i => i.Summary).ToList();
        return new RoadmapStop(IdOf(App, name), name, last.Title, RoadmapStopKind.Out, null, last.Due, [], notes);
    }

    // By number, so that 1.9 comes before 1.10; a part that is no number counts as 0 ("1.32.x").
    private static Version VersionOf(string name)
    {
        var parts = name.Trim().Split('.').Select(p => int.TryParse(Digits().Match(p).Value, out var n) ? n : 0).ToList();
        return new Version(parts.ElementAtOrDefault(0), parts.ElementAtOrDefault(1), parts.ElementAtOrDefault(2));
    }

    private static string IdOf(string word, string name) =>
        $"{word}-{Unsafe().Replace(name.Trim(), "-")}".ToLowerInvariant();

    [GeneratedRegex("<details class=\"whatsnew-operators\">.*?</details>", RegexOptions.Singleline)]
    private static partial Regex Operators();

    [GeneratedRegex("<li>(?<text>.*?)</li>", RegexOptions.Singleline)]
    private static partial Regex ListEntry();

    [GeneratedRegex("<[^>]*>")]
    private static partial Regex Tag();

    [GeneratedRegex("^[0-9]{1,6}")]
    private static partial Regex Digits();

    [GeneratedRegex("[^A-Za-z0-9.]+")]
    private static partial Regex Unsafe();
}
