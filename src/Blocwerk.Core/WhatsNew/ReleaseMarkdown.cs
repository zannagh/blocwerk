// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.RegularExpressions;
using Markdig;
using Markdig.Renderers.Html;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace Blocwerk.Core.WhatsNew;

/// <summary>
/// Renders release notes from GitHub to HTML that is safe to put on the page as markup.
/// </summary>
/// <remarks>
/// The notes are written by whoever can publish a release, and the page renders them as raw markup,
/// so this is the whole of the defence: raw HTML in the Markdown is disabled (Markdig writes it out
/// escaped, as text), a link or image whose URL is not http(s) or mailto loses the URL, and every
/// link opens in a new tab with <c>rel="noopener noreferrer"</c>. Markdig's generic-attributes
/// extension is deliberately NOT enabled: <c>{onclick=...}</c> after a link would set an attribute.
/// </remarks>
public static partial class ReleaseMarkdown
{
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .DisableHtml()
        .UseAutoLinks()
        .UsePipeTables()
        .UseTaskLists()
        .UseEmphasisExtras()
        .Build();

    /// <summary>The notes as safe HTML; empty for no notes.</summary>
    public static string ToSafeHtml(string? markdown)
    {
        if (string.IsNullOrWhiteSpace(markdown))
        {
            return string.Empty;
        }

        markdown = StripGenerated(markdown);
        if (string.IsNullOrWhiteSpace(markdown))
        {
            return string.Empty;
        }

        var document = Markdown.Parse(markdown, Pipeline);
        foreach (var link in document.Descendants<LinkInline>())
        {
            link.Url = SafeUrl(link.Url);
            if (!link.IsImage)
            {
                MarkExternal(link);
            }
        }

        foreach (var autolink in document.Descendants<AutolinkInline>())
        {
            autolink.Url = SafeUrl(autolink.Url) ?? string.Empty;
            MarkExternal(autolink);
        }

        return FoldOperatorNotes(document.ToHtml(Pipeline));
    }

    /// <summary>
    /// Drops what GitHub generates when a release has no written notes: pull-request bullets ("... by @user in
    /// https://github.com/.../pull/1"), first-contribution bullets and the "Full Changelog" link, and the "What's
    /// Changed" or "New Contributors" heading once nothing is left under it. Hand-written notes pass through, even under a
    /// heading of the same name, and so does anything inside a code fence.
    /// </summary>
    internal static string StripGenerated(string markdown)
    {
        var kept = new List<string>();
        var fenced = false;
        foreach (var line in markdown.Replace("\r\n", "\n").Split('\n'))
        {
            var trimmed = line.Trim();
            if (trimmed.StartsWith("```", StringComparison.Ordinal) || trimmed.StartsWith("~~~", StringComparison.Ordinal))
            {
                fenced = !fenced;
            }

            if (!fenced && IsGeneratedLine(trimmed))
            {
                continue;
            }

            kept.Add(line);
        }

        return string.Join('\n', DropEmptyGeneratedHeadings(kept)).Trim();
    }

    private static bool IsGeneratedLine(string line)
    {
        return GeneratedBullet().IsMatch(line) || FirstContribution().IsMatch(line) || FullChangelog().IsMatch(line);
    }

    // A "What's Changed" or "New Contributors" heading with only blank lines before the next heading (or the end) is left over.
    private static IEnumerable<string> DropEmptyGeneratedHeadings(List<string> lines)
    {
        for (var i = 0; i < lines.Count; i++)
        {
            if (IsGeneratedHeading(lines[i].Trim()))
            {
                var next = i + 1;
                while (next < lines.Count && lines[next].Trim().Length == 0)
                {
                    next++;
                }

                if (next >= lines.Count || lines[next].TrimStart().StartsWith('#'))
                {
                    continue;
                }
            }

            yield return lines[i];
        }
    }

    private static bool IsGeneratedHeading(string line)
    {
        if (!line.StartsWith('#'))
        {
            return false;
        }

        var title = line.TrimStart('#').Trim();
        return title.Equals("What's Changed", StringComparison.OrdinalIgnoreCase)
            || title.Equals("New Contributors", StringComparison.OrdinalIgnoreCase);
    }

    [GeneratedRegex(@"^[*-]\s.+\sby @[\w-]+ in https?://\S+$")]
    private static partial Regex GeneratedBullet();

    [GeneratedRegex(@"^[*-]\s+@[\w-]+ made their first contribution in https?://\S+$")]
    private static partial Regex FirstContribution();

    [GeneratedRegex(@"^\**Full Changelog\**:?\s*https?://\S+$", RegexOptions.IgnoreCase)]
    private static partial Regex FullChangelog();

    /// <summary>
    /// The section for people who run their own copy is long and rarely the reason to open the page:
    /// it becomes a closed disclosure. Our own markup around Markdig's output, never from the notes.
    /// </summary>
    private static string FoldOperatorNotes(string html)
    {
        const string heading = "<h3>For people who run Blocwerk</h3>";
        var start = html.IndexOf(heading, StringComparison.Ordinal);
        if (start < 0)
        {
            return html;
        }

        var bodyStart = start + heading.Length;
        var next = NextHeading(html, bodyStart);
        var end = next < 0 ? html.Length : next;
        return html[..start]
            + "<details class=\"whatsnew-operators\"><summary>For people who run Blocwerk</summary>"
            + html[bodyStart..end]
            + "</details>"
            + html[end..];
    }

    /// <summary>The URL when it is absolute http(s) or mailto; otherwise null, which drops it.</summary>
    internal static string? SafeUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri))
        {
            return null;
        }

        return uri.Scheme is "http" or "https" or "mailto" ? url.Trim() : null;
    }

    // The section ends at the next heading of its own level or above.
    private static int NextHeading(string html, int from)
    {
        var ends = new[] { "<h1", "<h2", "<h3" }.Select(h => html.IndexOf(h, from, StringComparison.Ordinal)).Where(i => i >= 0).ToList();
        return ends.Count == 0 ? -1 : ends.Min();
    }

    private static void MarkExternal(MarkdownObject link)
    {
        var attributes = link.GetAttributes();
        attributes.AddPropertyIfNotExist("target", "_blank");
        attributes.AddPropertyIfNotExist("rel", "noopener noreferrer");
    }
}
