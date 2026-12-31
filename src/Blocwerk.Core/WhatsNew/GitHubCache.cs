// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.WhatsNew;

/// <summary>
/// One list read anonymously from GitHub and kept in memory: fetched at most once per
/// <see cref="ReleaseNotesOptions.CacheDuration"/> for the whole app, revalidated with its ETag (a 304 does not count
/// against the limit of 60 calls an hour), a failure remembered for <see cref="ReleaseNotesOptions.FailureBackoff"/>,
/// the last good answer kept, and one fetch bounded by <see cref="ReleaseNotesOptions.Timeout"/>.
/// </summary>
/// <typeparam name="T">What is kept.</typeparam>
/// <param name="options">The times.</param>
/// <param name="time">The clock.</param>
/// <param name="logger">Where a failure is told.</param>
/// <param name="what">What is read, as words for the log.</param>
/// <param name="repository">The repository read, for the log.</param>
/// <param name="fetch">
/// Reads it: given the ETag of the kept answer (null without one), answers the new value (null when GitHub says the kept
/// one is still current) and the ETag to ask with next time.
/// </param>
internal sealed class GitHubCache<T>(
    ReleaseNotesOptions options,
    TimeProvider time,
    ILogger logger,
    string what,
    string repository,
    Func<string?, CancellationToken, Task<(T? Value, string? ETag)>> fetch) : IDisposable
    where T : class
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private T? cached;
    private string? etag;
    private DateTimeOffset nextRefreshAt = DateTimeOffset.MinValue;

    /// <summary>The kept answer, refreshed when its time is up; null when GitHub never gave one. Never throws.</summary>
    /// <param name="cancellationToken">The caller's.</param>
    /// <returns>The last good answer.</returns>
    public async Task<T?> GetAsync(CancellationToken cancellationToken)
    {
        try
        {
            await gate.WaitAsync(cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return cached;
        }

        try
        {
            if (time.GetUtcNow() >= nextRefreshAt)
            {
                await RefreshAsync(cancellationToken);
            }

            return cached;
        }
        finally
        {
            gate.Release();
        }
    }

    /// <inheritdoc />
    public void Dispose() => gate.Dispose();

    private async Task RefreshAsync(CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        try
        {
            timeout.CancelAfter(options.Timeout);
            var (value, next) = await fetch(cached is null ? null : etag, timeout.Token);
            if (value is not null)
            {
                cached = value;
                etag = next;
            }

            nextRefreshAt = time.GetUtcNow() + options.CacheDuration;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // The caller going away is not GitHub failing: leave the next view free to try again.
        }
        catch (Exception ex)
        {
            // Anything at all (GitHub down or rate-limited, a timeout, bad JSON, a malformed ApiBaseUrl) is the
            // fallback, never an error page: back off and keep serving what there is.
            nextRefreshAt = time.GetUtcNow() + options.FailureBackoff;
            logger.LogWarning(ex, "Could not read the {What} of {Repository} from GitHub", what, repository);
        }
    }
}
