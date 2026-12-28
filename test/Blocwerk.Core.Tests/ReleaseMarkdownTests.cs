// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.WhatsNew;

namespace Blocwerk.Core.Tests;

public class ReleaseMarkdownTests
{
    [Theory]
    [InlineData("<script>alert(1)</script>")]
    [InlineData("Fixes things.\n\n<script>alert(1)</script>\n")]
    [InlineData("inline <script>alert(1)</script> here")]
    [InlineData("<img src=x onerror=alert(1)>")]
    [InlineData("<iframe src=\"https://evil.example\"></iframe>")]
    public void Raw_html_in_the_notes_never_renders_as_markup(string markdown)
    {
        var html = ReleaseMarkdown.ToSafeHtml(markdown);

        Assert.DoesNotContain("<script", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<img", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("<iframe", html, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData("[click](javascript:alert(1))")]
    [InlineData("[click](JavaScript:alert(1))")]
    [InlineData("[click](data:text/html;base64,PHNjcmlwdD4=)")]
    [InlineData("![x](javascript:alert(1))")]
    [InlineData("[click][ref]\n\n[ref]: javascript:alert(1)")]
    [InlineData("<javascript:alert(1)>")]
    public void Script_urls_are_dropped(string markdown)
    {
        var html = ReleaseMarkdown.ToSafeHtml(markdown);

        Assert.DoesNotContain("javascript:", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("data:", html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Generic_attributes_are_not_an_injection_route()
    {
        var html = ReleaseMarkdown.ToSafeHtml("[x](https://example.com){onclick=alert(1)}");

        Assert.DoesNotContain("onclick=\"", html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Links_and_bare_urls_open_in_a_new_tab_with_noopener()
    {
        var html = ReleaseMarkdown.ToSafeHtml(
            "* fix: things by @zannagh in [#219](https://github.com/zannagh/blocwerk/pull/219)\n\n"
            + "**Compare**: https://github.com/zannagh/blocwerk/compare/a...b");

        Assert.Contains("<a href=\"https://github.com/zannagh/blocwerk/pull/219\"", html, StringComparison.Ordinal);
        Assert.Contains("<a href=\"https://github.com/zannagh/blocwerk/compare/a...b\"", html, StringComparison.Ordinal);
        Assert.Equal(2, CountOf(html, "rel=\"noopener noreferrer\""));
        Assert.Equal(2, CountOf(html, "target=\"_blank\""));
        Assert.Contains("<strong>Compare</strong>", html, StringComparison.Ordinal);
        Assert.Contains("<li>", html, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void No_notes_render_as_nothing(string? markdown)
    {
        Assert.Equal(string.Empty, ReleaseMarkdown.ToSafeHtml(markdown));
    }

    private static int CountOf(string text, string part)
    {
        return (text.Length - text.Replace(part, string.Empty, StringComparison.Ordinal).Length) / part.Length;
    }

    [Fact]
    public void Generated_whats_changed_lines_and_the_full_changelog_link_are_dropped()
    {
        const string generated = "## What's Changed\n* feat: x by @someone in https://github.com/o/r/pull/1\n\n\n**Full Changelog**: https://github.com/o/r/compare/1...2";

        Assert.Equal(string.Empty, ReleaseMarkdown.ToSafeHtml(generated));
    }

    [Fact]
    public void Curated_notes_keep_their_text_and_fold_the_operator_section()
    {
        var html = ReleaseMarkdown.ToSafeHtml("## Blocwerk 1.25.0\n\nLog from the map.\n\n### For people who run Blocwerk\n\n- No migrations.\n");

        Assert.Contains("Log from the map.", html);
        Assert.Contains("<details class=\"whatsnew-operators\"><summary>For people who run Blocwerk</summary>", html);
        Assert.Contains("No migrations.", html);
        Assert.DoesNotContain("<details open", html);
    }

    [Fact]
    public void A_hand_written_whats_changed_section_and_changelog_wording_stay()
    {
        var html = ReleaseMarkdown.ToSafeHtml("## What's Changed\n\n- The map keeps its zoom.\n- Logging works offline.\n\nFull Changelog is on the releases page.");

        Assert.Contains("What&#39;s Changed", html.Replace("'", "&#39;"), StringComparison.Ordinal);
        Assert.Contains("The map keeps its zoom.", html, StringComparison.Ordinal);
        Assert.Contains("Full Changelog is on the releases page.", html, StringComparison.Ordinal);
    }

    [Fact]
    public void Generated_contributor_blocks_go_with_their_heading()
    {
        var html = ReleaseMarkdown.ToSafeHtml("## What's Changed\n* feat: x by @a in https://github.com/o/r/pull/1\n\n## New Contributors\n* @b made their first contribution in https://github.com/o/r/pull/2\n");

        Assert.Equal(string.Empty, html);
    }

    [Fact]
    public void Generated_looking_lines_inside_a_code_fence_stay()
    {
        var html = ReleaseMarkdown.ToSafeHtml("Example:\n\n```\n* fix: x by @a in https://github.com/o/r/pull/1\n```\n");

        Assert.Contains("by @a in", html, StringComparison.Ordinal);
    }

    [Fact]
    public void The_operator_section_ends_at_the_next_heading_of_any_level_up_to_three()
    {
        var html = ReleaseMarkdown.ToSafeHtml("### For people who run Blocwerk\n\n- No migrations.\n\n## Later\n\nAfter.\n");

        Assert.Contains("No migrations.</li>\n</ul>\n</details>", html, StringComparison.Ordinal);
        Assert.Contains("<h2>Later</h2>", html, StringComparison.Ordinal);
    }
}
