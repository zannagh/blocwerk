// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Assets;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Feed;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services;

/// <summary>
/// Frees a clip's file of what the recording device wrote into it, the place above all, without converting it: the picture
/// and the sound are copied into a new file, nothing else. For a clip that could not be converted, and once for every clip
/// from before the cleaning.
/// </summary>
/// <remarks>
/// Safe to stop at any point. The new file is written beside the old one, has to play, and is swapped in by the one write
/// that also sets <see cref="BetaVideo.MetadataRemovedAt"/>; the old file goes after that. A file left behind by a crash in
/// between belongs to no row, and <see cref="BetaVideoLeftovers"/> counts it. Runs in the normalizer's worker only, so a clip
/// is never cleaned and converted at the same time.
/// </remarks>
public sealed class BetaVideoCleaner(
    RootDbContextFactory contexts,
    IBetaVideoStorage storage,
    IVideoTranscoder transcoder,
    ILogger<BetaVideoCleaner> logger)
{
    /// <summary>How much shorter than its source a copy may read, in seconds; more means that something is missing.</summary>
    private const double ShorterBySeconds = 1;

    /// <summary>The oldest clip that is not waiting to be converted and whose file is not known to be clean.</summary>
    /// <param name="skip">Clips not to look at again.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The clip, or null when there is none left.</returns>
    public async Task<Guid?> NextAsync(IReadOnlyCollection<Guid> skip, CancellationToken ct)
    {
        await using var db = contexts.CreateUnfilteredDbContext();
        var id = await db.BetaVideos
            .Where(v => v.MetadataRemovedAt == null
                && (v.EncodingStatus == BetaVideoEncodingStatus.Ready || v.EncodingStatus == BetaVideoEncodingStatus.Failed)
                && !skip.Contains(v.Id))
            .OrderBy(v => v.CreatedAt)
            .Select(v => v.Id)
            .FirstOrDefaultAsync(ct);
        return id == Guid.Empty ? null : id;
    }

    /// <summary>How many files in the store belong to no clip (<see cref="BetaVideoLeftovers.CountAsync"/>).</summary>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The number.</returns>
    public Task<int> CountUnnamedFilesAsync(CancellationToken ct) => BetaVideoLeftovers.CountAsync(contexts, storage, DateTimeOffset.UtcNow, ct);

    /// <summary>Cleans one clip. One that cannot be cleaned stays as it is, for its uploader only.</summary>
    /// <param name="videoId">The clip.</param>
    /// <param name="ct">Cancellation; the clip is then left as it was.</param>
    /// <returns>What came of it.</returns>
    public async Task<BetaVideoCleanOutcome> CleanAsync(Guid videoId, CancellationToken ct)
    {
        BetaVideoSource? source = null;
        string? copy = null;
        try
        {
            var stored = await LoadAsync(videoId, ct);
            if (stored is null || stored.IsClean)
            {
                return BetaVideoCleanOutcome.NotNeeded;
            }

            source = await BetaVideoSource.ResolveAsync(contexts, storage, videoId, stored, ct);
            var probe = await transcoder.ProbeAsync(source.Path, ct);
            copy = await CopyAsync(source.Path, probe, ct);
            var preview = await PlayAsync(copy, probe, ct);
            var keepsLadder = await transcoder.IsLadderCleanAsync(storage.GetHlsDirectory(videoId), ct);

            var type = ContentTypeOf(copy);
            var size = new FileInfo(copy).Length;
            var name = storage.Commit(copy, Path.GetExtension(copy));
            copy = null;
            return await SwapAsync(videoId, stored, new CleanFile(name, type, size, preview, keepsLadder));
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return await GiveUpAsync(videoId, ex);
        }
        finally
        {
            Discard(source?.LegacyTemp);
            Discard(copy);
        }
    }

    // MP4 plays everywhere, but does not take every codec: MOV takes what phones write, WebM only its own.
    private static string[] Containers(VideoProbeResult probe) =>
        probe.VideoCodec is "vp8" or "vp9" or "av1" ? [".mp4", ".webm"] : [".mp4", ".mov"];

    private static string ContentTypeOf(string path) => Path.GetExtension(path) switch
    {
        ".webm" => "video/webm",
        ".mov" => "video/quicktime",
        _ => "video/mp4",
    };

    private async Task<BetaVideoStored?> LoadAsync(Guid videoId, CancellationToken ct)
    {
        await using var db = contexts.CreateUnfilteredDbContext();
        return await db.BetaVideos.AsNoTracking()
            .Where(v => v.Id == videoId)
            .Select(v => new BetaVideoStored(v.StoragePath, v.FileName, v.Data != null, v.MetadataRemovedAt != null))
            .FirstOrDefaultAsync(ct);
    }

    private async Task<string> CopyAsync(string source, VideoProbeResult probe, CancellationToken ct)
    {
        var containers = Containers(probe);
        for (var i = 0; ; i++)
        {
            var path = storage.CreateTempPath(containers[i]);
            try
            {
                await transcoder.CopyWithoutMetadataAsync(source, path, ct);
                return path;
            }
            catch (InvalidOperationException) when (i < containers.Length - 1)
            {
                Discard(path);
            }
            catch
            {
                Discard(path);
                throw;
            }
        }
    }

    // The copy plays when it is as long as its source and a picture can be decoded from it. That picture is the preview.
    private async Task<byte[]> PlayAsync(string copy, VideoProbeResult source, CancellationToken ct)
    {
        var probe = await transcoder.ProbeAsync(copy, ct);
        if (probe.VideoCodec is null || probe.DurationSeconds < source.DurationSeconds - ShorterBySeconds)
        {
            throw new InvalidOperationException("The copy without metadata is not complete.");
        }

        var picture = await transcoder.ExtractPosterAsync(copy, probe.DurationSeconds, ct);
        ct.ThrowIfCancellationRequested();
        return picture ?? throw new InvalidOperationException("The copy without metadata does not play.");
    }

    // Only what ffmpeg says about the file itself takes the clip from the members, never the state of the server.
    private async Task<BetaVideoCleanOutcome> GiveUpAsync(Guid videoId, Exception reason)
    {
        if (reason is not InvalidOperationException or VideoToolMissingException
            || reason.Message.Contains("No space left", StringComparison.OrdinalIgnoreCase))
        {
            logger.LogWarning(reason, "Beta clip {VideoId} could not be cleaned now; it stays as it was.", videoId);
            return BetaVideoCleanOutcome.Postponed;
        }

        logger.LogWarning(reason, "Beta clip {VideoId} could not be freed of its metadata; only its uploader gets it.", videoId);
        try
        {
            await using var db = contexts.CreateUnfilteredDbContext();
            var target = db.BetaVideos.Where(v => v.Id == videoId && v.MembersKeepUncleaned);
            await FeedVideoBulk.StatusAsync(
                db,
                "video-uncleaned",
                target,
                (IQueryable<BetaVideo> locked) => locked.ExecuteUpdateAsync(s => s.SetProperty(v => v.MembersKeepUncleaned, false), CancellationToken.None),
                await StatusAsync(db, videoId),
                null,
                logger,
                CancellationToken.None);
            return BetaVideoCleanOutcome.Refused;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Could not record that beta clip {VideoId} cannot be cleaned.", videoId);
            return BetaVideoCleanOutcome.Postponed;
        }
    }

    private static Task<BetaVideoEncodingStatus> StatusAsync(BlocwerkDbContext db, Guid videoId) =>
        db.BetaVideos.Where(v => v.Id == videoId).Select(v => v.EncodingStatus).FirstOrDefaultAsync(CancellationToken.None);

    // Not cancellable: from here on it is a moment, and stopping it would only leave a file behind.
    private async Task<BetaVideoCleanOutcome> SwapAsync(Guid videoId, BetaVideoStored old, CleanFile file)
    {
        var written = 0;
        var gone = false;
        try
        {
            await using var db = contexts.CreateUnfilteredDbContext();
            var target = db.BetaVideos.Where(v => v.Id == videoId && v.StoragePath == old.StoragePath && v.MetadataRemovedAt == null);
            written = await FeedVideoBulk.StatusAsync(
                db, "video-clean", target, (IQueryable<BetaVideo> locked) => WriteAsync(locked, file), await StatusAsync(db, videoId), null, logger, CancellationToken.None);
        }
        finally
        {
            // Also when the write threw: it may have been saved all the same.
            gone = written == 0 && await BetaVideoLeftovers.DropUnnamedAsync(contexts, storage, videoId, file.Name, logger);
        }

        if (written == 0)
        {
            return gone ? BetaVideoCleanOutcome.NotNeeded : BetaVideoCleanOutcome.Postponed;
        }

        storage.Delete(old.StoragePath);
        if (!file.KeepsLadder)
        {
            storage.DeleteHlsDirectory(videoId);
        }

        logger.LogInformation("Beta clip {VideoId} freed of its metadata ({Bytes} bytes)", videoId, file.Size);
        return BetaVideoCleanOutcome.Cleaned;
    }

    private static Task<int> WriteAsync(IQueryable<BetaVideo> target, CleanFile file) =>
        target.ExecuteUpdateAsync(
            s => s
                .SetProperty(v => v.StoragePath, file.Name)
                .SetProperty(v => v.ContentType, file.ContentType)
                .SetProperty(v => v.SizeBytes, file.Size)
                .SetProperty(v => v.Data, (byte[]?)null)
                .SetProperty(v => v.HasHls, v => v.HasHls && file.KeepsLadder)
                .SetProperty(v => v.Thumbnail, file.Preview)
                .SetProperty(v => v.ThumbnailSha256, ContentHash.Of(file.Preview))
                .SetProperty(v => v.MetadataRemovedAt, DateTimeOffset.UtcNow),
            CancellationToken.None);

    private void Discard(string? path)
    {
        try
        {
            if (path is not null)
            {
                File.Delete(path);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(ex, "Could not delete the temp file {Path} of a beta clip.", path);
        }
    }

    private sealed record CleanFile(string Name, string ContentType, long Size, byte[] Preview, bool KeepsLadder);
}
