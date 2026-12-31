// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Blocwerk.Core.WhatsNew;

/// <summary>
/// Reads the public repository's releases anonymously and keeps them in memory for an hour.
/// </summary>
/// <remarks>
/// How often GitHub is asked, and what a failure does, is <see cref="GitHubCache{T}"/>; paging is
/// <see cref="GitHubPages"/>.
/// </remarks>
public sealed partial class GitHubReleaseNotesService : IReleaseNotesService, IDisposable
{
    /// <summary>The named HttpClient this service reads GitHub through.</summary>
    public const string HttpClientName = "github-releases";

    private readonly IHttpClientFactory httpClientFactory;
    private readonly ReleaseNotesOptions options;
    private readonly GitHubCache<List<ReleaseNote>> cache;
    private readonly string repository;
    private readonly string htmlBaseUrl;

    public GitHubReleaseNotesService(
        IHttpClientFactory clientFactory,
        IOptions<ReleaseNotesOptions> releaseOptions,
        ILogger<GitHubReleaseNotesService> serviceLogger,
        TimeProvider? timeProvider = null)
    {
        httpClientFactory = clientFactory;
        options = releaseOptions.Value;
        repository = RepositoryOf(options);
        htmlBaseUrl = string.IsNullOrWhiteSpace(options.HtmlBaseUrl) ? "https://github.com" : options.HtmlBaseUrl.TrimEnd('/');
        cache = new GitHubCache<List<ReleaseNote>>(
            options, timeProvider ?? TimeProvider.System, serviceLogger, "release notes", repository, FetchAsync);
    }

    private string RepositoryHtmlUrl => $"{htmlBaseUrl}/{repository}";

    /// <inheritdoc />
    public async Task<ReleaseFeed> GetAsync(CancellationToken cancellationToken = default)
    {
        var releases = await cache.GetAsync(cancellationToken);
        return new ReleaseFeed(releases ?? [], releases is not null, $"{RepositoryHtmlUrl}/releases", RepositoryHtmlUrl);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        cache.Dispose();
    }

    /// <summary>The configured repository as owner/name, or the default when it is missing or malformed.</summary>
    internal static string RepositoryOf(ReleaseNotesOptions options) =>
        RepositoryPattern().IsMatch(options.Repository ?? string.Empty)
            ? options.Repository!
            : ReleaseNotesOptions.DefaultRepository;

    /// <summary>The releases newest first, or null when GitHub says the cached list is still current.</summary>
    private async Task<(List<ReleaseNote>?, string?)> FetchAsync(string? etag, CancellationToken cancellationToken)
    {
        // Every deploy publishes a prerelease, so the last stable release can sit pages down.
        var (entries, next, _) = await GitHubPages.ReadAsync<GitHubReleaseDto>(
            httpClientFactory.CreateClient(HttpClientName),
            PageUrl,
            etag,
            options.MaxPages,
            read => read.Any(d => !d.Draft && !d.Prerelease && !string.IsNullOrWhiteSpace(d.TagName)),
            cancellationToken);
        var releases = entries?.Where(d => !d.Draft && !string.IsNullOrWhiteSpace(d.TagName))
            .Select(ToNote)
            .OrderByDescending(r => r.PublishedAt ?? DateTimeOffset.MinValue)
            .ToList();
        return (releases, next);
    }

    private Uri PageUrl(int page)
    {
        return new Uri($"{options.ApiBaseUrl.TrimEnd('/')}/repos/{repository}/releases?per_page={GitHubPages.PageSize}&page={page}");
    }

    private ReleaseNote ToNote(GitHubReleaseDto dto)
    {
        var tag = dto.TagName!.Trim();
        var htmlUrl = ReleaseMarkdown.SafeUrl(dto.HtmlUrl) ?? $"{RepositoryHtmlUrl}/releases/tag/{Uri.EscapeDataString(tag)}";
        var name = string.IsNullOrWhiteSpace(dto.Name) ? tag : dto.Name.Trim();
        return new ReleaseNote(tag, name, dto.PublishedAt, dto.Prerelease, htmlUrl, ReleaseMarkdown.ToSafeHtml(dto.Body));
    }

    [GeneratedRegex("^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$")]
    private static partial Regex RepositoryPattern();
}
