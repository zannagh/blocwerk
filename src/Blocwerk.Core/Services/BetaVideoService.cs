using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Assets;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Feed;
using Blocwerk.Core.Telemetry;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services;

public interface IBetaVideoService
{
    /// <summary>
    /// Records a clip that has already been written to the beta-video store. The upload endpoint
    /// streams and (if needed) transcodes the file, then calls this to create the row.
    /// </summary>
    Task<BetaVideoInfo> AddVideoFromFileAsync(
        Guid boulderId,
        string storedName,
        long sizeBytes,
        string contentType,
        byte[]? thumbnail,
        string? fileName);

    /// <summary>
    /// Convenience path for in-memory bytes (tests, tiny clips): writes them to the store and
    /// records the row. <paramref name="thumbnail"/> is the poster frame, or null.
    /// </summary>
    Task<BetaVideoInfo> AddVideoAsync(
        Guid boulderId,
        byte[] data,
        string contentType,
        byte[]? thumbnail,
        string? fileName);

    /// <summary>Newest first. Metadata only — never the clip bytes.</summary>
    Task<List<BetaVideoInfo>> GetVideosAsync(Guid boulderId);

    /// <summary>The same list for an anonymous share-link viewer.</summary>
    Task<List<BetaVideoInfo>> GetVideosByShareTokenAsync(Guid boulderId, string shareToken);

    /// <summary>
    /// How to serve the clip (a disk path to stream, or legacy bytes). <paramref name="shareToken"/>
    /// takes the anonymous path when set; without it the caller must be signed in.
    /// </summary>
    Task<BetaVideoFile?> GetVideoFileAsync(Guid videoId, string? shareToken = null);

    /// <summary>The clip bytes (reads a disk-backed clip fully into memory — for small clips/tests only).</summary>
    Task<BetaVideoContent?> GetVideoContentAsync(Guid videoId, string? shareToken = null);

    /// <summary>The poster frame, or null when this clip has none.</summary>
    Task<BetaVideoContent?> GetThumbnailAsync(Guid videoId, string? shareToken = null);

    /// <summary>
    /// The physical directory of a clip's HLS ladder when the caller may have it AND the clip is
    /// <see cref="BetaVideoEncodingStatus.Ready"/> with a ladder on disk; otherwise null. Access is
    /// decided by exactly the same gate as <see cref="GetVideoFileAsync"/> (wall membership, or a
    /// matching share token on the anonymous path), so the HLS route inherits the byte route's model.
    /// The returned directory is a serving root only — the caller resolves the requested file within it.
    /// </summary>
    Task<string?> GetHlsDirectoryAsync(Guid videoId, string? shareToken = null);

    /// <summary>
    /// Deletes a clip (row and stored file): its uploader, an admin of its wall, or an administrator of the installation
    /// (<see cref="ModerationRights"/>).
    /// </summary>
    Task DeleteVideoAsync(Guid videoId);

    /// <summary>
    /// Throws unless the signed-in caller is allowed to add a clip to <paramref name="boulderId"/>.
    /// Called by the upload endpoint BEFORE a byte is written, so an unauthorized caller cannot make
    /// the server spend disk and a transcode on a file it will then refuse.
    /// </summary>
    /// <exception cref="UnauthorizedAccessException">Nobody is signed in.</exception>
    /// <exception cref="InvalidOperationException">No such boulder, or the caller is not a member of its wall.</exception>
    /// <exception cref="TermsNotAcceptedException">The account has not agreed to the community rules (a kiosk session is exempt).</exception>
    Task EnsureCanUploadAsync(Guid boulderId);

    /// <summary>
    /// Queues clips for the background normalizer by marking them <see cref="BetaVideoEncodingStatus.Pending"/>
    /// and waking the worker. <paramref name="all"/> forces every clip to be re-encoded; otherwise only
    /// clips that are not already <see cref="BetaVideoEncodingStatus.Ready"/> are re-queued. A clip
    /// currently <see cref="BetaVideoEncodingStatus.Processing"/> is left alone in both cases so the
    /// re-queue cannot race the worker. Returns how many rows were queued. Asserts the app-admin role
    /// internally (installation-wide write), so it is safe even without the admin page's gate.
    /// </summary>
    /// <exception cref="UnauthorizedAccessException">The caller is not an administrator of the installation.</exception>
    Task<int> RequestReencodeAsync(bool all);
}

public partial class BetaVideoService : IBetaVideoService
{
    private readonly IDbContextFactory<BlocwerkDbContext> dbContextFactory;
    private readonly ICurrentUserService currentUserService;
    private readonly IActivityLogService activityLogService;
    private readonly IBetaVideoStorage storage;
    private readonly ILogger<BetaVideoService> logger;
    private readonly IPushNotificationService? pushNotificationService;
    private readonly BetaVideoNormalizationSignal? normalizationSignal;
    private readonly Blocwerk.Core.Public.PublicVideoAccess? publicAccess;
    private readonly IKioskContext? kioskContext;
    private readonly Gyms.SectionNames sectionNames;

    public BetaVideoService(
        IDbContextFactory<BlocwerkDbContext> dbContextFactory,
        ICurrentUserService currentUserService,
        IActivityLogService activityLogService,
        IBetaVideoStorage storage,
        ILogger<BetaVideoService> logger,
        IPushNotificationService? pushNotificationService = null,
        BetaVideoNormalizationSignal? normalizationSignal = null,
        Blocwerk.Core.Public.PublicVideoAccess? publicAccess = null,
        IKioskContext? kioskContext = null,
        Gyms.SectionNames? sectionNames = null)
    {
        this.sectionNames = sectionNames ?? new Gyms.SectionNames();
        this.publicAccess = publicAccess;
        this.kioskContext = kioskContext;
        this.dbContextFactory = dbContextFactory;
        this.currentUserService = currentUserService;
        this.activityLogService = activityLogService;
        this.storage = storage;
        this.logger = logger;
        this.pushNotificationService = pushNotificationService;
        this.normalizationSignal = normalizationSignal;
    }

    public async Task<BetaVideoInfo> AddVideoFromFileAsync(
        Guid boulderId,
        string storedName,
        long sizeBytes,
        string contentType,
        byte[]? thumbnail,
        string? fileName)
    {
        using var op = BlocwerkMetrics.TimeOperation("BetaVideo.Add");
        try
        {
            if (sizeBytes <= 0)
            {
                throw new InvalidOperationException("The video file is empty.");
            }

            if (string.IsNullOrWhiteSpace(contentType)
                || !contentType.StartsWith("video/", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Only video files can be uploaded as beta.");
            }

            // Not worth failing the upload over: a preview that cannot be used is dropped, and the
            // tile falls back to its placeholder.
            thumbnail = BetaVideoPreview.Clean(thumbnail);

            var user = await currentUserService.GetCurrentUserAsync();
            await using var db = await dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = user.Id;

            var boulder = await db.Boulders.FirstOrDefaultAsync(b => b.Id == boulderId);
            if (boulder is null)
            {
                logger.LogWarning("Cannot add beta video: boulder {BoulderId} not found for {UserId}", boulderId, user.Id);
                throw new InvalidOperationException("Boulder not found");
            }

            // Boulder has no query filter of its own (only Wall does), so membership is checked
            // explicitly here rather than being assumed from the read having succeeded.
            await EnsureMemberAsync(db, boulderId, boulder.WallId, user.Id);
            TermsGuard.EnsureAccepted(user, kioskContext);

            var video = new BetaVideo
            {
                BoulderId = boulderId,
                UploadedByUserId = user.Id,
                ContentType = contentType,
                FileName = Truncate(fileName, 256),
                SizeBytes = sizeBytes,
                StoragePath = storedName,
                Thumbnail = thumbnail,

                // Every new upload is stored verbatim and normalized to a web-safe MP4 asynchronously,
                // so the request never blocks on ffmpeg. The player shows a "processing" state until
                // the background worker (woken by the signal below) flips this to Ready.
                EncodingStatus = BetaVideoEncodingStatus.Pending,
            };

            db.BetaVideos.Add(video);
            await db.SaveChangesAsync();

            normalizationSignal?.Signal();

            BlocwerkMetrics.RecordBetaVideoUploaded(boulder.WallId, sizeBytes);

            logger.LogInformation(
                "Beta video {VideoId} ({Bytes} bytes) added on boulder {BoulderId} by {UserId}",
                video.Id, sizeBytes, boulderId, user.Id);

            await activityLogService.LogAsync(boulder.WallId, boulderId, ActivityType.BetaVideoUploaded);

            // After the commit: tell the boulder's setters + creator. Guarded internally, so it can
            // never break or block the upload.
            if (pushNotificationService is not null)
            {
                await pushNotificationService.NotifyBetaAsync(boulderId, user.Id);
            }

            return new BetaVideoInfo(
                video.Id,
                boulderId,
                user.Id,
                user.Name,
                video.CreatedAt,
                video.ContentType,
                video.SizeBytes,
                thumbnail is { Length: > 0 } && MemberOf(db) is not null,
                video.HasHls,
                video.EncodingStatus,
                boulder.WallId);
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    public async Task<BetaVideoInfo> AddVideoAsync(
        Guid boulderId,
        byte[] data,
        string contentType,
        byte[]? thumbnail,
        string? fileName)
    {
        if (data.Length == 0)
        {
            throw new InvalidOperationException("The video file is empty.");
        }

        var extension = Path.GetExtension(fileName ?? string.Empty);
        var temp = storage.CreateTempPath(extension);
        string storedName;
        try
        {
            await File.WriteAllBytesAsync(temp, data);
            storedName = storage.Commit(temp, extension);
        }
        catch
        {
            if (File.Exists(temp))
            {
                File.Delete(temp);
            }

            throw;
        }

        try
        {
            return await AddVideoFromFileAsync(boulderId, storedName, data.Length, contentType, thumbnail, fileName);
        }
        catch
        {
            storage.Delete(storedName);
            throw;
        }
    }

    public async Task<List<BetaVideoInfo>> GetVideosAsync(Guid boulderId)
    {
        using var op = BlocwerkMetrics.TimeOperation("BetaVideo.List");
        try
        {
            // Same gate as the clip bytes: wall membership, decided by the wall query filter. The
            // list is metadata only, but it still names the people who uploaded.
            await using var db = await OpenReadableAsync(shareToken: null);
            if (await Access.GymClimberAccess.OpenForBoulderAsync(db, boulderId, db.CurrentUserId, SectionAccess.Read))
            {
                // The cast says who is left out, blocks included.
                var section = await sectionNames.MeetAsync(db, boulderId, db.CurrentUserId);
                var clips = await ProjectAsync(db.BetaVideos.IgnoreQueryFilters([BlocwerkDbContext.BlockedFilter])
                    .Where(v => v.BoulderId == boulderId && section.Uploaders.Contains(v.UploadedByUserId))
                    .Where(Gyms.SectionNames.WatchedBy(db.CurrentUserId)), MemberOf(db));
                return clips.ConvertAll(section.Show);
            }

            return await ProjectAsync(db.BetaVideos
                .Where(v => v.BoulderId == boulderId
                            && db.Walls.Any(w => w.Id == v.Boulder.WallId))
                .ListedFor(MemberOf(db)), MemberOf(db));
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    public async Task<List<BetaVideoInfo>> GetVideosByShareTokenAsync(Guid boulderId, string shareToken)
    {
        using var op = BlocwerkMetrics.TimeOperation("BetaVideo.ListByShareToken");
        try
        {
            await using var db = await dbContextFactory.CreateDbContextAsync();
            if (await UsableTokenAsync(db, shareToken) is null)
            {
                return await GetVideosOfMemberAsync(boulderId);
            }

            db.CurrentUserId = Guid.Empty;
            return await ProjectAsync(db.BetaVideos
                .Where(v => v.BoulderId == boulderId)
                .OnSharedWall(shareToken), memberId: null);
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    public async Task<BetaVideoFile?> GetVideoFileAsync(Guid videoId, string? shareToken = null)
    {
        using var op = BlocwerkMetrics.TimeOperation("BetaVideo.GetContent");
        try
        {
            await using var db = await dbContextFactory.CreateDbContextAsync();
            var (meta, forVisitor) = await ReadAsync(db, videoId, shareToken, q => q
                .Select(v => new { v.StoragePath, v.ContentType, v.FileName, v.EncodingStatus, HasData = v.Data != null })
                .FirstOrDefaultAsync());

            if (meta is null)
            {
                return null;
            }

            if (!string.IsNullOrEmpty(meta.StoragePath))
            {
                var path = storage.ResolvePhysicalPath(meta.StoragePath);
                return path is not null && File.Exists(path)
                    ? new BetaVideoFile(path, null, meta.ContentType, meta.FileName, meta.EncodingStatus) { ForVisitor = forVisitor }
                    : null;
            }

            if (!meta.HasData)
            {
                return null;
            }

            var (bytes, _) = await ReadAsync(db, videoId, shareToken, q => q.Select(v => v.Data).FirstOrDefaultAsync());
            return bytes is { Length: > 0 }
                ? new BetaVideoFile(null, bytes, meta.ContentType, meta.FileName, meta.EncodingStatus) { ForVisitor = forVisitor }
                : null;
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    public async Task<BetaVideoContent?> GetVideoContentAsync(Guid videoId, string? shareToken = null)
    {
        var file = await GetVideoFileAsync(videoId, shareToken);
        if (file is null)
        {
            return null;
        }

        var bytes = file.Bytes ?? await File.ReadAllBytesAsync(file.PhysicalPath!);
        return new BetaVideoContent(bytes, file.ContentType);
    }

    public Task<BetaVideoContent?> GetThumbnailAsync(Guid videoId, string? shareToken = null) =>
        LoadContentAsync(videoId, shareToken, thumbnail: true);

    public async Task<string?> GetHlsDirectoryAsync(Guid videoId, string? shareToken = null)
    {
        using var op = BlocwerkMetrics.TimeOperation("BetaVideo.GetHls");
        try
        {
            // Members and share links only: a visitor is not served HLS and plays the progressive file instead.
            await using (var links = await dbContextFactory.CreateDbContextAsync())
            {
                shareToken = await UsableTokenAsync(links, shareToken);
            }

            await using var db = await OpenReadableAsync(shareToken);
            var meta = await (await SectionVideoAsync(db, videoId) ?? AccessibleVideos(db, videoId, shareToken))
                .Select(v => new { v.EncodingStatus, v.HasHls })
                .FirstOrDefaultAsync();

            // Serve HLS only for a Ready clip that actually has a ladder; anything else (denied by the
            // wall/token gate above → null meta, still Pending/Processing/Failed, or MP4-only) 404s so
            // the player falls back to the progressive MP4 route.
            if (meta is null || meta.EncodingStatus != BetaVideoEncodingStatus.Ready || !meta.HasHls)
            {
                return null;
            }

            var directory = storage.GetHlsDirectory(videoId);
            return Directory.Exists(directory) ? directory : null;
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    public async Task DeleteVideoAsync(Guid videoId)
    {
        using var op = BlocwerkMetrics.TimeOperation("BetaVideo.Delete");
        try
        {
            var user = await currentUserService.GetCurrentUserAsync();
            await using var db = await dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = user.Id;

            // The uploader may always (in a gym's section not on a tablet); anyone else as a moderator (ModerationRights).
            var clip = await db.BetaVideos.IgnoreQueryFilters()
                .Where(v => v.Id == videoId)
                .Select(v => new { v.UploadedByUserId, v.BoulderId, v.Boulder.WallId })
                .FirstOrDefaultAsync();
            var allowed = clip is not null
                && ((clip.UploadedByUserId == user.Id && !await ModerationRights.IsInSectionAsync(db, clip.WallId, CancellationToken.None))
                    || await ModerationRights.MayRemoveAsync(db, clip.WallId, clip.UploadedByUserId, user.Id, CancellationToken.None));

            // The bulk delete below is invisible to the guest guard, so it asks here (an app admin's removal is exempt).
            if (allowed && !db.GuestWritesAllowed)
            {
                await Access.GuestAccess.EnsureNotGuestAsync(db, clip!.WallId, user.Id);
            }

            IReadOnlyList<BetaVideoFiles> deleted;
            await using (var transaction = await db.Database.BeginTransactionAsync())
            {
                deleted = await BetaVideoDeletion.DeleteRowsAsync(
                    db, db.BetaVideos.IgnoreQueryFilters().Where(v => allowed && v.Id == videoId), announce: true, logger, CancellationToken.None);
                await transaction.CommitAsync();
            }

            if (deleted.Count == 0)
            {
                logger.LogWarning("Cannot delete beta video {VideoId}: not found for {UserId}", videoId, user.Id);
                throw new InvalidOperationException("Beta video not found");
            }

            BetaVideoDeletion.DeleteFiles(storage, deleted, logger);
            logger.LogInformation("Beta video {VideoId} by {AuthorId} deleted by {UserId}", videoId, clip!.UploadedByUserId, user.Id);
            if (ModerationRights.IsModeration(clip.UploadedByUserId, user.Id))
            {
                db.ActivityLog.Add(ModerationLog.Entry(clip.WallId, clip.BoulderId, user.Id, ActivityType.BetaVideoRemoved));
                await db.SaveChangesAsync();
            }
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    public async Task EnsureCanUploadAsync(Guid boulderId)
    {
        var user = await currentUserService.GetCurrentUserAsync();
        await using var db = await dbContextFactory.CreateDbContextAsync();
        db.CurrentUserId = user.Id;

        var wallId = await db.Boulders
            .Where(b => b.Id == boulderId)
            .Select(b => (Guid?)b.WallId)
            .FirstOrDefaultAsync();

        if (wallId is null)
        {
            throw new InvalidOperationException("Boulder not found");
        }

        await EnsureMemberAsync(db, boulderId, wallId.Value, user.Id);
        TermsGuard.EnsureAccepted(user, kioskContext);
    }

    public async Task<int> RequestReencodeAsync(bool all)
    {
        using var op = BlocwerkMetrics.TimeOperation("BetaVideo.RequestReencode");
        try
        {
            var user = await currentUserService.GetCurrentUserAsync();
            await using var db = await dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = Guid.Empty;

            // Defense in depth: this ExecuteUpdate reaches every clip in the installation (BetaVideo
            // carries no query filter of its own), so it must not be reachable without the app-admin
            // role even if a future caller forgets the page gate. Decided against the database exactly
            // as AppAdminHandler decides the AppAdmin policy — never taken from the caller/UI.
            await AppAdminGuard.EnsureAppAdminAsync(db, user.Id, CancellationToken.None);

            // A Processing row is being written by the worker right now; flipping it to Pending would
            // race the worker's MarkReady, so it is excluded from BOTH paths. A genuinely stranded
            // Processing row is re-picked by the boot-time stale-Processing reset instead.
            var query = all
                ? db.BetaVideos.Where(v => v.EncodingStatus != BetaVideoEncodingStatus.Processing)
                : db.BetaVideos.Where(v => v.EncodingStatus != BetaVideoEncodingStatus.Ready
                                           && v.EncodingStatus != BetaVideoEncodingStatus.Processing);

            var queued = await FeedVideoBulk.StatusAsync(
                db,
                "video-reencode",
                query,
                (IQueryable<BetaVideo> locked) => locked.ExecuteUpdateAsync(s => s.SetProperty(v => v.EncodingStatus, BetaVideoEncodingStatus.Pending)),
                BetaVideoEncodingStatus.Pending,
                hasHls: null,
                logger,
                CancellationToken.None);

            if (queued > 0)
            {
                normalizationSignal?.Signal();
            }

            logger.LogInformation("Queued {Count} beta clip(s) for re-encode (all={All})", queued, all);
            return queued;
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    private static Task<List<BetaVideoInfo>> ProjectAsync(IQueryable<BetaVideo> query, Guid? memberId) =>
        query
            .AsNoTracking()
            .OrderByDescending(v => v.CreatedAt)

            // The last argument is a boolean, not the bytes: poster frames are fetched by the
            // tiles themselves, one request each, so the list query stays blob-free.
            // By its hash a preview goes to everybody on the wall alike: an uploader alone gets no hash and asks by id.
            .Select(v => new BetaVideoInfo(
                v.Id,
                v.BoulderId,
                v.UploadedByUserId,

                // Server-side projection: the User.Name computed property is not mapped, so inline
                // its fallback (custom name when set, else the OAuth name) for EF to translate.
                v.UploadedBy.CustomDisplayName ?? v.UploadedBy.DisplayName,
                v.CreatedAt,
                v.ContentType,
                v.SizeBytes,
                v.Thumbnail != null && v.Thumbnail.Length > 0 && (v.MetadataRemovedAt != null || (memberId != null && (v.MembersKeepUncleaned || v.UploadedByUserId == memberId))),
                v.HasHls,
                v.EncodingStatus,
                v.Boulder.WallId,
                ContentHash.ToHex(v.MetadataRemovedAt != null || (memberId != null && v.MembersKeepUncleaned) ? v.ThumbnailSha256 : null),
                v.MetadataRemovedAt == null && !v.MembersKeepUncleaned && v.EncodingStatus >= BetaVideoEncodingStatus.Ready))
            .ToListAsync();

    /// <summary>
    /// Shared read path for both blobs. Access mirrors the wall photo endpoints: a share token
    /// must match the boulder's wall, and without one the caller has to be signed in.
    /// </summary>
    private async Task<BetaVideoContent?> LoadContentAsync(Guid videoId, string? shareToken, bool thumbnail)
    {
        using var op = BlocwerkMetrics.TimeOperation(thumbnail ? "BetaVideo.GetThumbnail" : "BetaVideo.GetContent");
        try
        {
            await using var db = await dbContextFactory.CreateDbContextAsync();
            var (bytes, forVisitor) = await ReadAsync(db, videoId, shareToken, q => q.Select(v => v.Thumbnail).FirstOrDefaultAsync());
            return bytes is { Length: > 0 }
                ? new BetaVideoContent(bytes, "image/jpeg") { ForVisitor = forVisitor }
                : null;
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    /// <summary>
    /// Access mirrors the wall photo endpoints: a share token must match the boulder's wall, and
    /// without one the caller has to be a MEMBER of the boulder's wall — being signed in at all is
    /// not enough. The context therefore carries the caller's id on the non-share path, so the wall
    /// query filter becomes the membership check that <see cref="AccessibleVideos"/> leans on; the
    /// share path leaves it open (Guid.Empty) because an anonymous viewer has no membership.
    /// </summary>
    private async Task<BlocwerkDbContext> OpenReadableAsync(string? shareToken)
    {
        var currentUserId = Guid.Empty;
        if (string.IsNullOrEmpty(shareToken))
        {
            var user = await currentUserService.GetCurrentUserAsync();
            currentUserId = user.Id;
        }

        var db = await dbContextFactory.CreateDbContextAsync();
        db.CurrentUserId = currentUserId;
        return db;
    }

    /// <summary>
    /// The clip, if this caller may have it. <see cref="BetaVideo"/> carries no query filter of its
    /// own, so the non-share branch reaches the only filtered entity in the model — the wall — and
    /// lets its filter decide. Without that predicate the id alone was the whole check and any
    /// signed-in session could read every clip in the installation. Which of
    /// them may have a file not known to be clean is <see cref="BetaVideoGrants"/>'s.
    /// </summary>
    private IQueryable<BetaVideo> AccessibleVideos(BlocwerkDbContext db, Guid videoId, string? shareToken)
    {
        var query = db.BetaVideos.AsNoTracking().Where(v => v.Id == videoId);
        return string.IsNullOrEmpty(shareToken)
            ? query.Where(v => db.Walls.Any(w => w.Id == v.Boulder.WallId)).WithFileFor(MemberOf(db))
            : query.OnSharedWall(shareToken);
    }

    // The signed-in member for BetaVideoGrants; nobody on a tablet, whoever is picked there.
    private Guid? MemberOf(BlocwerkDbContext db) => kioskContext is { IsKiosk: true } ? null : db.CurrentUserId;

    private static string? Truncate(string? value, int max) =>
        string.IsNullOrWhiteSpace(value) ? null
        : value.Length <= max ? value
        : value[..max];

    /// <summary>
    /// Beta clips are for wall members. The boulder table carries no query filter, so this is the
    /// only thing standing between a signed-in stranger and every boulder in the installation.
    /// </summary>
    private static async Task EnsureMemberAsync(BlocwerkDbContext db, Guid boulderId, Guid wallId, Guid userId)
    {
        // A gym's admins and moderators run its walls without a member row.
        if (await Access.GymClimberAccess.OpenForBoulderAsync(db, boulderId, userId, SectionAccess.TakePart))
        {
            await Access.SectionLimits.EnsureRoomAsync(db, userId, ActivityType.BetaVideoUploaded);
            return;
        }

        var isMember = await db.WallMembers.AnyAsync(m => m.WallId == wallId && m.UserId == userId)
            || await Access.GymWallAccess.RoleAsync(db, wallId, userId) is not null;
        if (!isMember)
        {
            throw new InvalidOperationException("Only wall members can do this");
        }

        await Access.GuestAccess.EnsureNotGuestAsync(db, wallId, userId);
    }
}
