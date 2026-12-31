// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.WhatsNew;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Blocwerk.Core.Roadmap;

/// <summary>
/// Reads the roadmap's issues and the milestones anonymously, each as the release notes are read
/// (<see cref="GitHubCache{T}"/>): together with them three calls an hour, and none that counts while nothing changed.
/// </summary>
public sealed class GitHubRoadmapService : IRoadmapService, IDisposable
{
    private const int MaxPages = 3;

    private readonly IHttpClientFactory httpClientFactory;
    private readonly string apiUrl;
    private readonly RoadmapReader reader;
    private readonly GitHubCache<List<RoadmapItem>> items;
    private readonly GitHubCache<List<RoadmapMilestone>> milestones;

    public GitHubRoadmapService(
        IHttpClientFactory clientFactory,
        IOptions<ReleaseNotesOptions> releaseOptions,
        ILogger<GitHubRoadmapService> logger,
        TimeProvider? timeProvider = null)
    {
        var options = releaseOptions.Value;
        var time = timeProvider ?? TimeProvider.System;
        httpClientFactory = clientFactory;
        Repository = GitHubReleaseNotesService.RepositoryOf(options);
        apiUrl = $"{options.ApiBaseUrl.TrimEnd('/')}/repos/{Repository}";
        reader = new RoadmapReader(logger);
        items = new GitHubCache<List<RoadmapItem>>(options, time, logger, "roadmap issues", Repository, ReadItemsAsync);
        milestones = new GitHubCache<List<RoadmapMilestone>>(options, time, logger, "milestones", Repository, ReadMilestonesAsync);
    }

    /// <inheritdoc />
    public string Repository { get; }

    /// <inheritdoc />
    public async Task<RoadmapData?> GetAsync(CancellationToken cancellationToken = default)
    {
        var issues = items.GetAsync(cancellationToken);
        var releases = milestones.GetAsync(cancellationToken);
        await Task.WhenAll(issues, releases);
        return await issues is { } read && await releases is { } named ? new RoadmapData(read, named) : null;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        items.Dispose();
        milestones.Dispose();
    }

    private async Task<(List<RoadmapItem>?, string?)> ReadItemsAsync(string? etag, CancellationToken cancellationToken)
    {
        var (entries, next) = await ReadAsync<GitHubIssueDto>("issues?labels=roadmap&state=all&sort=updated&direction=desc", etag, cancellationToken);
        return (entries is null ? null : reader.Items(entries), next);
    }

    private async Task<(List<RoadmapMilestone>?, string?)> ReadMilestonesAsync(string? etag, CancellationToken cancellationToken)
    {
        var (entries, next) = await ReadAsync<GitHubMilestoneDto>("milestones?state=all", etag, cancellationToken);
        return (entries is null ? null : reader.Milestones(entries), next);
    }

    private async Task<(List<T>? Entries, string? ETag)> ReadAsync<T>(string what, string? etag, CancellationToken cancellationToken)
    {
        var (entries, next, pages) = await GitHubPages.ReadAsync<T>(
            httpClientFactory.CreateClient(GitHubReleaseNotesService.HttpClientName),
            page => new Uri($"{apiUrl}/{what}&per_page={GitHubPages.PageSize}&page={page}"),
            etag,
            MaxPages,
            enough: null,
            cancellationToken);

        // A change further down leaves the first page as it was, so its ETag only stands for a list of one page.
        return (entries, pages > 1 ? null : next);
    }
}
