// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Configuration;
using Markdig;

namespace Blocwerk.Core.Legal;

/// <summary>
/// The community rules shown on <c>/terms</c>. The text lives in one Markdown file next to this class
/// (<c>CommunityRules.md</c>, embedded in the assembly), so replacing it changes nothing else.
/// </summary>
public static class CommunityRules
{
    private const string ResourceName = "Blocwerk.Core.Legal.CommunityRules.md";

    // The text is ours, not a user's: raw HTML stays off anyway, so the file can only ever be Markdown.
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder().DisableHtml().UseAutoLinks().Build();

    private static readonly Lazy<string> Rendered = new(Render);

    /// <summary>The rules as HTML, with <c>{contact}</c> replaced by <see cref="BlocwerkContact.Email"/>.</summary>
    public static string Html => Rendered.Value;

    /// <summary>The Markdown as stored, before rendering.</summary>
    internal static string ReadMarkdown()
    {
        using var stream = typeof(CommunityRules).Assembly.GetManifestResourceStream(ResourceName)
                           ?? throw new InvalidOperationException($"Embedded resource {ResourceName} is missing.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    private static string Render() =>
        Markdown.ToHtml(ReadMarkdown().Replace("{contact}", BlocwerkContact.Email, StringComparison.Ordinal), Pipeline);
}
