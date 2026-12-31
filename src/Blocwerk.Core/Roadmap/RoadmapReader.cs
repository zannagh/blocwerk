// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Collections.Concurrent;
using System.Globalization;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Roadmap;

/// <summary>
/// What of GitHub's answer goes on the page. Anybody can open an issue on a public repository, so only one written by
/// somebody who belongs to it is ever read.
/// </summary>
/// <param name="logger">Told once about each issue and milestone that is left out for what is in it.</param>
internal sealed class RoadmapReader(ILogger logger)
{
    private const string TitlePrefix = "[ROADMAP]";

    private readonly ConcurrentDictionary<string, bool> told = new(StringComparer.Ordinal);

    /// <summary>The issues as items, without those left out.</summary>
    public List<RoadmapItem> Items(IEnumerable<GitHubIssueDto> issues) =>
        issues.Select(Item).OfType<RoadmapItem>().ToList();

    /// <summary>The milestones named for a lane.</summary>
    public List<RoadmapMilestone> Milestones(IEnumerable<GitHubMilestoneDto> milestones) =>
        milestones.Select(Milestone).OfType<RoadmapMilestone>().ToList();

    private static bool OfTheRepository(string? association) => association is "OWNER" or "MEMBER" or "COLLABORATOR";

    // The same for a milestone and for the issues in it, so that the two still match once cut.
    private static string TitleOf(GitHubMilestoneDto milestone) => RoadmapText.Line(milestone.Title, 60) ?? string.Empty;

    private RoadmapItem? Item(GitHubIssueDto issue)
    {
        var closed = string.Equals(issue.State, "closed", StringComparison.OrdinalIgnoreCase);
        if (!OfTheRepository(issue.AuthorAssociation) || issue.PullRequest is not null
            || (closed && issue.StateReason is "not_planned" or "duplicate"))
        {
            return null;
        }

        var title = issue.Title?.Trim() ?? string.Empty;
        if (title.StartsWith(TitlePrefix, StringComparison.OrdinalIgnoreCase))
        {
            title = title[TitlePrefix.Length..];
        }

        var short_ = RoadmapText.Line(title, 120);
        var answers = RoadmapBodyParser.Parse(issue.Body);
        if (short_ is null || answers is null)
        {
            Tell($"issue {issue.Number}", "it is not written as the roadmap form writes it");
            return null;
        }

        var milestone = issue.Milestone is null ? null : TitleOf(issue.Milestone);
        if (milestone is not null && RoadmapView.LaneOf(milestone) is null)
        {
            Tell($"issue {issue.Number}", "its milestone is for neither the website nor the app");
            return null;
        }

        return new RoadmapItem(
            issue.Number,
            short_,
            answers.Area,
            answers.Summary,
            answers.Now,
            closed ? RoadmapItem.Steps : answers.Done,
            milestone);
    }

    private RoadmapMilestone? Milestone(GitHubMilestoneDto milestone)
    {
        var title = TitleOf(milestone);
        if (RoadmapView.LaneOf(title) is null)
        {
            Tell($"milestone {title}", "its title starts with neither 'Website ' nor 'App '");
            return null;
        }

        // due_on is a day, written as midnight somewhere: the day is taken as written, never shifted to a time zone.
        DateOnly? due = milestone.DueOn is { Length: >= 10 } text
            && DateOnly.TryParseExact(text[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day)
                ? day
                : null;
        var closed = string.Equals(milestone.State, "closed", StringComparison.OrdinalIgnoreCase);
        return new RoadmapMilestone(title, RoadmapText.Line(milestone.Description, 240), closed, due);
    }

    private void Tell(string what, string why)
    {
        if (told.TryAdd($"{what}: {why}", true))
        {
            logger.LogWarning("The roadmap leaves out {What}: {Why}", what, why);
        }
    }
}
