using Blocwerk.Core.OwnRunners;
using System.Runtime.ExceptionServices;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Capture;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Feed;
using Blocwerk.Core.HoldStacks;
using Blocwerk.Core.Recognition.Remote;
using Blocwerk.Core.WallUndo;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services;

/// <summary>
/// The staging half of the big-wall update: validating the uploaded capture, persisting the staged
/// panels and running hold detection on them — everything BEFORE the matcher. Matching lives in the
/// main partial (<see cref="ResumeAsync"/> / BuildSessionAsync) and runs as a separate step, so the
/// user can correct the detection first and have those corrections feed the proposals.
/// </summary>
public partial class WallBigUpdateService
{
    /// <inheritdoc/>
    public Task<BigUpdateSession> StageAsync(
        Guid wallId, IReadOnlyList<BigUpdatePhoto> photos, bool takeOverExisting = false, bool fullRevision = false) =>
        StageAsync(wallId, photos, takeOverExisting, fullRevision, scanModelId: null);

    private async Task<BigUpdateSession> StageAsync(
        Guid wallId, IReadOnlyList<BigUpdatePhoto> photos, bool takeOverExisting, bool fullRevision, Guid? scanModelId)
    {
        EnsureRecognitionOn();
        var user = await currentUserService.GetCurrentUserAsync();
        await using var db = await dbContextFactory.CreateDbContextAsync();
        db.CurrentUserId = user.Id;
        await WallAdminGuard.EnsureWallAdminAsync(db, wallId, user.Id, CancellationToken.None);

        var wall = await db.Walls.FirstOrDefaultAsync(w => w.Id == wallId)
            ?? throw new UserFacingException("Wall not found");

        if (!fullRevision)
        {
            await OwnRunnersOnlyWalls.EnsureMayUpdateAsync(db, wallId);
        }

        ValidateStagedPhotos(photos);
        await EnsureOldHoldsHaveAPhotoAsync(db, wall);
        if (fullRevision)
        {
            await EnsureFullRevisionCoversWallAsync(db, wall, photos);
        }

        if (scanModelId is { } modelId)
        {
            await EnsureScanFitsWallAsync(db, wall, photos, modelId);
        }

        photos = await PrepareStagedPhotosAsync(photos);

        var stagedGen = wall.CurrentGeneration + 1;

        // Refuse by default rather than silently destroying an in-flight update. The old unconditional
        // restart-discard was scoped by wall+generation, not by user, so a second admin opening the wizard
        // wiped the first admin's staged photos and every decision. An explicit takeover is still possible
        // (the caller offers resume-or-discard first), and it records the supersession properly below.
        await ClearForStagingAsync(db, wallId, stagedGen, user.Id, takeOverExisting);

        // Open the wall-update batch here (after validation and any takeover, so a rejected start records
        // nothing) and hold it for the whole method: the staging INSERTs below land in it, and PromoteAsync
        // later RESUMES this same open batch. That makes the staged-hold creations part of the one unit the
        // promote seals — so reverting/replaying the update is self-contained. Null in tests.
        using var journalBatch = changeJournal?.BeginWallUpdateBatch(wallId);
        using var stagedAudience = FeedAudienceScope.Begin(FeedAudience.Setters);
        using var feedScope = FeedScope.Begin(wallId, ChangeJournal.WallUpdateBatchLabel);

        var centerPanelId = await StageAndDetectAsync(db, wall, photos, stagedGen, user.Id);
        var opened = WallUpdateSessions.Open(db, wallId, stagedGen, user.Id);
        (opened.FullRevision, opened.ScanModelId) = (fullRevision, scanModelId);
        await SaveStagedOrReportRaceAsync(db, wallId, user.Id, scanModelId);

        // Stop at the staged state: the detections are persisted but NOT yet matched. The user reviews
        // and corrects them first (pre-match touch-up), and the matcher runs afterwards over the
        // corrected rows via ResumeAsync — so an added/moved/deleted hold feeds the carryover and
        // overlap proposals instead of being fixed up after the fact.
        var session = await BuildStagedSessionAsync(db, wall.Id, centerPanelId, stagedGen);
        logger.LogInformation(
            "Big update staged on wall {WallId} by {UserId}: {Panels} staged panel(s), matching deferred",
            wallId, user.Id, session.Neighbours.Count + 1);
        return session;
    }

    /// <summary>
    /// Commits the staging, turning the lost half of a start race into the ordinary conflict.
    /// <para>
    /// The open-session check in <see cref="ClearForStagingAsync"/> is a read with no lock behind it, so
    /// two admins tapping "Update wall" in the same window both get past it. The STORE settles it: the
    /// partial unique index on the wall's open session — and, independently, the unique index on the
    /// staged panel's (WallId, Col, Row, Generation) — rejects the loser, and because this is one
    /// SaveChanges the whole staging rolls back rather than leaving half an update behind. Reported as
    /// the same <see cref="WallUpdateSessionConflictException"/> the read path raises, so the wizard
    /// offers resume-or-discard instead of surfacing a database error.
    /// </para>
    /// </summary>
    private async Task SaveStagedOrReportRaceAsync(BlocwerkDbContext db, Guid wallId, Guid userId, Guid? scanModelId)
    {
        try
        {
            await using var transaction = await WallStartLock.HoldAsync(db, wallId);
            if (scanModelId is not null && !await WallStartLock.StillActiveAsync(db, wallId, scanModelId))
            {
                throw new UserFacingException("The wall's 3D model changed just now. Bring the scan in again.");
            }

            await db.SaveChangesAsync();
            await transaction.CommitAsync();
        }
        catch (DbUpdateException ex)
        {
            // A fresh context: the failed one's change tracker still holds the rejected rows.
            await using var probe = await dbContextFactory.CreateDbContextAsync();
            var winner = await WallUpdateSessions.FindOpenAsync(probe, wallId);
            if (winner is null)
            {
                // Not the race this guards — some other write failure. Let it surface as itself.
                throw;
            }

            logger.LogInformation(
                ex, "Concurrent big update start on wall {WallId} by {UserId} lost the race", wallId, userId);
            throw new WallUpdateSessionConflictException(
                await WallUpdateSessionDescriptor.DescribeAsync(probe, winner));
        }
    }

    /// <summary>
    /// Makes the wall ready to be staged into: refuses when another update is already open (unless the
    /// caller explicitly takes it over), and otherwise clears whatever staged residue is there.
    /// <para>
    /// A takeover is a real abandonment, so it is recorded as one: the superseded session is marked
    /// <see cref="WallUpdateSessionStatus.Discarded"/> and its open change-journal batch is SEALED, in the
    /// same shape <see cref="DiscardAsync"/> uses. Without the seal, the new update would append its
    /// staging into the abandoned update's batch and the two could never be reverted apart.
    /// </para>
    /// <para>
    /// The unconditional clear still runs when no session row exists: an update staged before sessions
    /// existed leaves staged panels with nothing to detect them by, and dropping that residue is the old
    /// idempotent-restart behaviour, which stays correct because nobody can be resuming it.
    /// </para>
    /// <para>
    /// A wall-update batch still open on this wall is SEALED first, on every path — not only on takeover.
    /// An open batch is otherwise resumed by the staging that follows, so a promote that crashed between
    /// its SaveChanges and its seal, or a legacy residue cleared with no session, would have the NEXT,
    /// unrelated update appended to it and the two could never be reverted apart.
    /// </para>
    /// </summary>
    private async Task ClearForStagingAsync(
        BlocwerkDbContext db, Guid wallId, int stagedGen, Guid userId, bool takeOverExisting)
    {
        var existing = await WallUpdateSessions.FindOpenAsync(db, wallId);
        if (existing is not null && !takeOverExisting)
        {
            throw new WallUpdateSessionConflictException(
                await WallUpdateSessionDescriptor.DescribeAsync(db, existing));
        }

        // Seal whatever was left open BEFORE recording anything, so the new update never inherits it.
        await SealOpenWallUpdateBatchAsync(wallId);

        if (existing is null && !await HasStagedResidueAsync(db, wallId, stagedGen))
        {
            // Nothing to abandon: don't open (and immediately seal) an empty batch on every clean start.
            return;
        }

        using (FeedAudienceScope.Begin(FeedAudience.Setters))
        using (FeedScope.Begin(wallId, ChangeJournal.WallUpdateBatchLabel))
        using (changeJournal?.BeginWallUpdateBatch(wallId))
        {
            await DiscardStagedAsync(db, wallId, stagedGen);
            await WallUpdateSessions.CloseOpenAsync(db, wallId, WallUpdateSessionStatus.Discarded, userId);
            await db.SaveChangesAsync();
        }

        // The abandonment is a complete unit of its own — its staging INSERTs and these DELETEs cancel
        // out — so seal it here too rather than letting the fresh staging append to it.
        await SealOpenWallUpdateBatchAsync(wallId);

        if (existing is not null)
        {
            logger.LogInformation(
                "Big update session {SessionId} on wall {WallId} superseded by {UserId}", existing.Id, wallId, userId);
        }
    }

    /// <summary>Seals any open wall-update batch on the wall. A no-op without a journal, or with none open.</summary>
    private async Task SealOpenWallUpdateBatchAsync(Guid wallId)
    {
        if (changeJournal is not null)
        {
            await changeJournal.SealWallUpdateBatchAsync(wallId);
        }
    }

    /// <summary>Whether update-staged panels are sitting on the wall at the target generation.</summary>
    private static Task<bool> HasStagedResidueAsync(BlocwerkDbContext db, Guid wallId, int stagedGen)
    {
        return db.WallPanels.AnyAsync(p =>
            p.WallId == wallId && p.Generation == stagedGen && p.StagedPhoto != null);
    }

    /// <summary>
    /// Rejects an upload that cannot be staged, BEFORE anything is written or journalled: an empty set,
    /// two photos on the same grid position, or a grid that is not closed toward the centre (see below).
    /// </summary>
    private static void ValidateStagedPhotos(IReadOnlyList<BigUpdatePhoto> photos)
    {
        if (photos.Count == 0)
        {
            throw new UserFacingException("At least one photo is required.");
        }

        var stagedPositions = photos.Select(p => (p.Col, p.Row)).ToHashSet();
        if (stagedPositions.Count != photos.Count)
        {
            throw new UserFacingException("Two photos share the same grid position.");
        }

        // Center-first (decision D-D): a non-centre panel may be re-photographed only together with the
        // panel one step toward the centre, so an outer panel never advances past a more-central one and
        // strands it a generation behind (a "hole"). Because every subset promote bumps the wall's
        // generation and no live panel is ever ahead of it, the inner neighbour can only reach the new
        // target generation by being part of THIS update — a live neighbour is at most the old generation.
        // So the staged set must be closed toward (0,0), which also guarantees the centre is always
        // present as the carryover anchor the rest of the flow relies on.
        foreach (var (col, row) in stagedPositions)
        {
            if (col == 0 && row == 0)
            {
                continue;
            }

            var toward = StepTowardCentre(col, row);
            if (!stagedPositions.Contains(toward))
            {
                throw new UserFacingException(
                    $"Center-first update: panel ({col},{row}) can only be updated together with its more-central "
                    + $"neighbour ({toward.Col},{toward.Row}). Re-photograph outward from the centre.");
            }
        }
    }

    /// <summary>
    /// Adds one staged <see cref="WallPanel"/> per uploaded photo and runs hold detection on each, adding
    /// the detections as staged holds at <paramref name="stagedGen"/>. Returns the centre (0,0) panel's id.
    /// Nothing is saved here — the caller commits.
    /// </summary>
    private async Task<Guid> StageAndDetectAsync(
        BlocwerkDbContext db,
        Wall wall,
        IReadOnlyList<BigUpdatePhoto> photos,
        int stagedGen,
        Guid userId)
    {
        var wallId = wall.Id;
        var centerPanelId = Guid.Empty;
        using var recognitionWall = RecognitionWallScope.Begin(wallId);
        RecognitionWallScope.AskedBy(userId);
        using var stop = new CancellationTokenSource();
        var queued = QueueDetections(photos, stop);
        try
        {
            for (var i = 0; i < photos.Count; i++)
            {
                centerPanelId = await StageOnePanelAsync(db, wall, photos[i], stagedGen, userId, queued?[i]) ?? centerPanelId;
            }
        }
        catch (Exception ex) when (queued is not null)
        {
            // A panel whose job the stop cancelled reports the failure that stopped it, not the cancellation.
            if (await StopQueuedAsync(queued, stop) is { } cause && ex is OperationCanceledException)
            {
                ExceptionDispatchInfo.Throw(cause);
            }

            throw;
        }

        return centerPanelId;
    }

    /// <inheritdoc/>
    public async Task<BigUpdateSession> GetStagedAsync(Guid wallId)
    {
        var user = await currentUserService.GetCurrentUserAsync();
        await using var db = await dbContextFactory.CreateDbContextAsync();
        db.CurrentUserId = user.Id;
        await WallAdminGuard.EnsureWallAdminAsync(db, wallId, user.Id, CancellationToken.None);

        var wall = await db.Walls.FirstOrDefaultAsync(w => w.Id == wallId)
            ?? throw new UserFacingException("Wall not found");

        var stagedGen = wall.CurrentGeneration + 1;
        var centerPanel = await db.WallPanels.FirstOrDefaultAsync(p =>
            p.WallId == wallId && p.Col == 0 && p.Row == 0
            && p.Generation == stagedGen && p.StagedPhoto != null)
            ?? throw new UserFacingException("No in-flight big update to resume.");

        return await BuildStagedSessionAsync(db, wallId, centerPanel.Id, stagedGen);
    }

    /// <summary>
    /// The pre-match view of the staged update: the centre panel plus every staged neighbour, each with
    /// no proposals. Enough for the hold-level review surfaces (which only need the staged panel ids)
    /// while costing nothing — no image loading, no matcher pass.
    /// </summary>
    private static async Task<BigUpdateSession> BuildStagedSessionAsync(
        BlocwerkDbContext db, Guid wallId, Guid centerPanelId, int stagedGen)
    {
        var neighbours = await db.WallPanels
            .Where(p => p.WallId == wallId && p.Generation == stagedGen
                && p.StagedPhoto != null && p.Id != centerPanelId)
            .OrderBy(p => p.Row).ThenBy(p => p.Col)
            .Select(p => new NeighbourOverlap(p.Id, p.Col, p.Row, new List<OverlapProposalDto>()))
            .ToListAsync();

        return new BigUpdateSession(wallId, centerPanelId, [], [], [], neighbours);
    }
}
