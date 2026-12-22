using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Feed;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services;

/// <summary>
/// The single, low-priority consumer of the beta-video normalize queue. Drains
/// <see cref="BetaVideoEncodingStatus.Pending"/> clips one at a time (transcoding is CPU-heavy and the
/// prod box is one small container), turning each into a web-safe MP4 via <see cref="BetaVideoNormalizer"/>.
/// </summary>
/// <remarks>
/// The queue is the database, not an in-memory list, so a backlog survives restarts and a new upload
/// or an admin re-encode is picked up simply by the row being <c>Pending</c>. The
/// <see cref="BetaVideoNormalizationSignal"/> only wakes this loop early; without it the fallback poll
/// still finds the work. On boot any clip left <c>Processing</c> by a previous shutdown is reset to
/// <c>Pending</c> so it is retried rather than stranded.
/// </remarks>
public sealed class BetaVideoNormalizationService : BackgroundService
{
    /// <summary>Re-poll even without a signal, so nothing is ever stranded by a missed wake.</summary>
    private static readonly TimeSpan PollInterval = TimeSpan.FromSeconds(30);

    private readonly RootDbContextFactory dbContextFactory;
    private readonly BetaVideoNormalizer normalizer;
    private readonly BetaVideoCleaner cleaner;
    private readonly BetaVideoNormalizationSignal signal;
    private readonly ILogger<BetaVideoNormalizationService> logger;

    /// <summary>What came of the clips from before the cleaning that this start tried: each once, not in a circle.</summary>
    private readonly Dictionary<Guid, BetaVideoCleanOutcome> tried = [];

    private bool cleaningReported;

    public BetaVideoNormalizationService(
        RootDbContextFactory dbContextFactory,
        BetaVideoNormalizer normalizer,
        BetaVideoCleaner cleaner,
        BetaVideoNormalizationSignal signal,
        ILogger<BetaVideoNormalizationService> logger)
    {
        this.dbContextFactory = dbContextFactory;
        this.normalizer = normalizer;
        this.cleaner = cleaner;
        this.signal = signal;
        this.logger = logger;
    }

    /// <summary>
    /// Cleans the next clip whose file is not known to be clean. Which ones are left is read from the rows each time, so a
    /// restart goes on where it stopped. Returns false when there is none, or at a shutdown.
    /// </summary>
    internal async Task<bool> CleanNextAsync(CancellationToken ct)
    {
        try
        {
            if (await cleaner.NextAsync(tried.Keys, ct) is not { } videoId)
            {
                await ReportCleaningAsync(ct);
                return false;
            }

            cleaningReported = false;
            tried[videoId] = await cleaner.CleanAsync(videoId, ct);
            return true;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            return false;
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Beta normalizer could not look for clips to clean; retrying after the poll interval.");
            return false;
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await ResetStaleProcessingAsync(stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            Guid? next;
            try
            {
                next = await NextPendingAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                // A transient DB hiccup must not kill the worker; wait and retry.
                logger.LogWarning(ex, "Beta normalizer could not read the queue; retrying after the poll interval.");
                next = null;
            }

            if (next is { } videoId)
            {
                try
                {
                    await normalizer.ProcessAsync(videoId, stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    return;
                }
                catch (Exception ex)
                {
                    // ProcessAsync is meant to contain its own failures, but a defence-in-depth catch
                    // here guarantees a single bad clip or DB blip can NEVER escape ExecuteAsync and
                    // trip BackgroundServiceExceptionBehavior.StopHost (which would take the whole app
                    // down, potentially crash-looping after a deploy). Log and move to the next clip.
                    logger.LogError(ex, "Beta normalizer failed to process clip {VideoId}; continuing.", videoId);
                }

                // Straight on to the next pending clip; only idle waits on the signal.
                continue;
            }

            // Nothing waits to be converted: one clip from before the cleaning, then look for new uploads again.
            if (await CleanNextAsync(stoppingToken))
            {
                continue;
            }

            try
            {
                await signal.WaitAsync(PollInterval, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
        }
    }

    // One line when nothing is left to try, with the files in the store that belong to no clip: counted, never deleted here.
    private async Task ReportCleaningAsync(CancellationToken ct)
    {
        if (cleaningReported)
        {
            return;
        }

        var unnamed = await cleaner.CountUnnamedFilesAsync(ct);
        cleaningReported = true;
        if (tried.Count == 0 && unnamed == 0)
        {
            return;
        }

        logger.LogInformation(
            "Old beta clips: {Cleaned} cleaned, {Failed} failed (for their uploader only), {Left} left for the next start. {Unnamed} files in the store belong to no clip.",
            tried.Values.Count(o => o == BetaVideoCleanOutcome.Cleaned),
            tried.Values.Count(o => o == BetaVideoCleanOutcome.Refused),
            tried.Values.Count(o => o == BetaVideoCleanOutcome.Postponed),
            unnamed);
    }

    private async Task<Guid?> NextPendingAsync(CancellationToken ct)
    {
        await using var db = dbContextFactory.CreateUnfilteredDbContext();
        var id = await db.BetaVideos
            .Where(v => v.EncodingStatus == BetaVideoEncodingStatus.Pending)
            .OrderBy(v => v.CreatedAt)
            .Select(v => v.Id)
            .FirstOrDefaultAsync(ct);

        return id == Guid.Empty ? null : id;
    }

    private async Task ResetStaleProcessingAsync(CancellationToken ct)
    {
        try
        {
            await using var db = dbContextFactory.CreateUnfilteredDbContext();
            var stale = db.BetaVideos.Where(v => v.EncodingStatus == BetaVideoEncodingStatus.Processing);
            var reset = await FeedVideoBulk.StatusAsync(
                db,
                "video-stale-reset",
                stale,
                (IQueryable<BetaVideo> locked) => locked.ExecuteUpdateAsync(s => s.SetProperty(v => v.EncodingStatus, BetaVideoEncodingStatus.Pending), ct),
                BetaVideoEncodingStatus.Pending,
                null,
                logger,
                ct);

            if (reset > 0)
            {
                logger.LogInformation("Reset {Count} beta clip(s) left Processing by a previous shutdown back to Pending.", reset);
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not reset stale Processing beta clips on startup.");
        }
    }
}
