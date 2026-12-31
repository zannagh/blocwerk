// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.RegularExpressions;

namespace Blocwerk.Core.Roadmap;

/// <summary>
/// Reads an issue written with .github/ISSUE_TEMPLATE/roadmap_item.yml: a "### Heading" before each answer,
/// "_No response_" for an empty one, five tick lines under Progress. Details is not shown and not read.
/// </summary>
internal static partial class RoadmapBodyParser
{
    private const string NoResponse = "_No response_";

    /// <summary>The answers of one issue.</summary>
    /// <param name="Area">The area.</param>
    /// <param name="Summary">The summary.</param>
    /// <param name="Now">What is happening, or null.</param>
    /// <param name="Done">The steps ticked from the first one on.</param>
    public sealed record Answers(string Area, string Summary, string? Now, int Done);

    /// <summary>The answers, or null when the body is not one the form wrote.</summary>
    /// <param name="body">The issue's body, with either line ending.</param>
    /// <returns>The answers.</returns>
    public static Answers? Parse(string? body)
    {
        var sections = Sections(body ?? string.Empty);
        var area = RoadmapText.Line(Answer(sections, "Area"), 40);
        var summary = RoadmapText.Line(Answer(sections, "Summary"), 240);
        var ticks = sections.TryGetValue("Progress", out var progress)
            ? progress.Select(line => Tick().Match(line)).Where(m => m.Success).ToList()
            : [];
        if (area is null || summary is null || ticks.Count != RoadmapItem.Steps)
        {
            return null;
        }

        var done = ticks.TakeWhile(m => m.Groups["mark"].Value is "x" or "X").Count();
        return new Answers(area, summary, RoadmapText.Line(Answer(sections, "Now"), 200), done);
    }

    private static Dictionary<string, List<string>> Sections(string body)
    {
        var sections = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        List<string>? open = null;
        foreach (var line in body.ReplaceLineEndings("\n").Split('\n'))
        {
            if (line.StartsWith("### ", StringComparison.Ordinal))
            {
                // The first of two same headings counts; a later one, inside Details say, changes nothing.
                var name = line[4..].Trim();
                open = [];
                sections.TryAdd(name, open);
                continue;
            }

            open?.Add(line);
        }

        return sections;
    }

    private static string? Answer(Dictionary<string, List<string>> sections, string heading)
    {
        if (!sections.TryGetValue(heading, out var lines))
        {
            return null;
        }

        var text = string.Join('\n', lines).Trim();
        return text.Length == 0 || text == NoResponse ? null : text;
    }

    [GeneratedRegex(@"^\s*[-*] \[(?<mark>[ xX])\] ")]
    private static partial Regex Tick();
}
