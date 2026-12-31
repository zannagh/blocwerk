// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace Blocwerk.Core.WhatsNew;

/// <summary>A list of GitHub's REST API, page after page, asked with the ETag of its first page.</summary>
internal static class GitHubPages
{
    /// <summary>The most entries GitHub puts on a page.</summary>
    public const int PageSize = 100;

    /// <summary>Reads pages until one is short, <paramref name="enough"/> says so or <paramref name="maxPages"/> are read.</summary>
    /// <typeparam name="T">One entry.</typeparam>
    /// <param name="client">The client.</param>
    /// <param name="pageUrl">The address of a page, counted from 1.</param>
    /// <param name="etag">The first page's ETag of the kept answer, or null.</param>
    /// <param name="maxPages">The most pages.</param>
    /// <param name="enough">Whether what was read so far will do.</param>
    /// <param name="cancellationToken">Ends the read.</param>
    /// <returns>
    /// The entries (null when the first page is unchanged), the first page's ETag and the number of pages read.
    /// </returns>
    public static async Task<(List<T>? Entries, string? ETag, int Pages)> ReadAsync<T>(
        HttpClient client,
        Func<int, Uri> pageUrl,
        string? etag,
        int maxPages,
        Func<List<T>, bool>? enough,
        CancellationToken cancellationToken)
    {
        var entries = new List<T>();
        string? firstPageEtag = null;
        var page = 1;
        for (; page <= Math.Max(1, maxPages); page++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, pageUrl(page));
            if (page == 1 && EntityTagHeaderValue.TryParse(etag, out var known))
            {
                request.Headers.IfNoneMatch.Add(known);
            }

            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            if (page == 1 && etag is not null && response.StatusCode == HttpStatusCode.NotModified)
            {
                return (null, etag, 0);
            }

            if (!response.IsSuccessStatusCode)
            {
                throw new HttpRequestException($"GitHub answered {(int)response.StatusCode}", null, response.StatusCode);
            }

            firstPageEtag ??= response.Headers.ETag?.ToString();
            var batch = await response.Content.ReadFromJsonAsync<List<T>>(cancellationToken) ?? [];
            entries.AddRange(batch);
            if (batch.Count < PageSize || enough?.Invoke(entries) == true)
            {
                break;
            }
        }

        return (entries, firstPageEtag, Math.Min(page, Math.Max(1, maxPages)));
    }
}
