using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Detection.Enrichment;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Feed;
using Blocwerk.Core.HoldLinks;
using Blocwerk.Core.HoldMoves;
using Blocwerk.Core.LookOver;
using Blocwerk.Core.WallUndo;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services;

/// <summary>
/// The commit and abandon halves of the big-wall update, plus the pure helpers shared with the
/// session builder. Under immutable generations, promotion RETAINS the old gen-N hold rows as history:
/// each carried hold gets a distinct gen-N+1 row (the promoted staged twin or a clone), a
/// <see cref="HoldGenerationLink"/> ties old to new, and the advancing boulders' <see cref="BoulderHold"/>s
/// are re-pointed onto the new row so boulders survive. See <see cref="CarryCentreHoldsAsync"/> (partial).
/// </summary>
public partial class WallBigUpdateService
{
    /// <inheritdoc/>
    public async Task PromoteAsync(
        Guid wallId, BigUpdateConfirmation confirmation, Guid? expectedSessionId = null, bool onlyFirstSetup = false)
    {
        using var recognitionWall = OwnRunners.OwnRunnersOnlyScope.Open(dbContextFactory, wallId);
        using var holdWrite = await WallHoldWriteLock.AcquireAsync(wallId);
        var user = await currentUserService.GetCurrentUserAsync();
        await using var db = await dbContextFactory.CreateDbContextAsync();
        db.CurrentUserId = user.Id;
        await WallAdminGuard.EnsureWallAdminAsync(db, wallId, user.Id, CancellationToken.None);

        // Identity first, before a single row or journal entry is written: the staged panels this promote
        // is about to bring live belong to whatever session is open NOW, while the confirmation was built
        // against the caller's. When those differ the caller is a stale circuit — its decisions describe
        // holds that no longer exist and its warp geometry is for a photo that was thrown away — so the
        // only safe answer is to refuse rather than to apply them to somebody else's capture.
        await WallUpdateSessions.EnsureCurrentAsync(db, wallId, expectedSessionId);
        await EnsureShapeStepSettledAsync(db, wallId);
        if (onlyFirstSetup && !await Refresh.WallFirstSetup.IsFirstSetupAsync(db, wallId))
        {
            throw new WallNoLongerEmptyException();
        }

        // Accepted "this hold moved" suggestions become Changed carry verdicts (decision D-A). Read from
        // the session just verified as the caller's, so every accept is honoured once, by the one path
        // that carries every other hold.
        confirmation = await AsPromotedAsync(db, wallId, confirmation);

        // Which carried holds physically moved, derived BEFORE the staged twins are touched. Refused when it differs from
        // what the user confirmed: the promote does only what was shown.
        var movePlan = await PlanHoldMovesAsync(db, confirmation);
        if (confirmation.ExpectedMovesVersion is { } confirmedMoves && confirmedMoves != movePlan.Version)
        {
            throw new UserFacingException("The moved holds changed since they were confirmed. Check the summary again.");
        }

        // Resume the SAME open wall-update batch the staging run (StageAsync) opened, so the staged-hold INSERTs
        // and this promote's carry writes are ONE self-contained, revertible/replayable unit — reverting
        // it undoes the staged-hold creations too, and replaying it recreates them. Null when the journal
        // isn't wired (e.g. unit tests); capture then falls back to per-SaveChanges adhoc batches.
        using var journalBatch = changeJournal?.BeginWallUpdateBatch(wallId);
        using var feedScope = FeedScope.Begin(wallId, ChangeJournal.WallUpdateBatchLabel);

        var wall = await db.Walls.FirstOrDefaultAsync(w => w.Id == wallId)
            ?? throw new UserFacingException("Wall not found");

        var undoRecord = await WallUpdateRecorder.BeginAsync(db, wall, user.Id);
        var oldGen = wall.CurrentGeneration;
        var newGen = oldGen + 1;
        var stagedGen = newGen;

        var centerPanel = await db.WallPanels.FirstOrDefaultAsync(p =>
            p.WallId == wallId && p.Col == 0 && p.Row == 0
            && p.Generation == stagedGen && p.StagedPhoto != null)
            ?? throw new UserFacingException("No in-flight big update to promote.");

        // Subset promote: only the re-photographed panels advance. Scope the carryover to old holds that
        // live on an updated panel — the holds on panels not re-shot are left entirely alone (they stay
        // at their generation and their panels derive IsOutdated from the bumped wall generation).
        var updatedPositions = await LoadUpdatedPositionsAsync(db, wallId, stagedGen);
        var panelPositions = await LoadPanelPositionsAsync(db, wallId);

        // The carry set is the holds on the LIVE panel at each updated position — including a panel an
        // earlier subset update skipped, whose holds are still live at their older generation.
        var liveUpdatedPanelIds = await LoadLiveUpdatedPanelIdsAsync(db, wallId, panelPositions, updatedPositions);
        var carriedOldHolds = await LoadCarriedOldHoldsAsync(db, wall, liveUpdatedPanelIds, updatedPositions);

        // Drop crash-mat / floor false holds BEFORE the carry so a mat accepted at an earlier generation
        // never gets a successor or a lineage link (the boulder-membership guard keeps referenced holds).
        // A full revision carries nothing: every old hold in scope retires without a successor.
        var fullRevision = await IsFullRevisionAsync(db, wallId);
        var oldHolds = fullRevision
            ? new Dictionary<Guid, Hold>()
            : (await FilterCarriedMatFalseHoldsAsync(db, carriedOldHolds)).ToDictionary(h => h.Id);

        // The mat/floor false holds this just dropped are still IN SCOPE of the promote: they live on a
        // re-shot panel and go historic with no successor, exactly like a hold the user removed. The link
        // carry has to be told about them or it reads them as "never carried" and leaves a link pointing
        // at — or worse, writes a fresh link row onto — a hold that just retired.
        var carriedScopeHoldIds = carriedOldHolds.Select(h => h.Id).ToHashSet();
        var centerStaged = await db.Holds
            .Where(h => h.WallPanelId == centerPanel.Id && h.Generation == stagedGen)
            .ToDictionaryAsync(h => h.Id);

        // Map each updated grid position to its NEW-generation staged panel row, so a carried old hold on
        // ANY re-shot panel (the centre OR a co-updated neighbour) advances/clones onto the new-generation
        // row of ITS OWN position — never onto the centre. Without this, an updated neighbour's old holds
        // (which land in oldHolds via the carry scope but have no twin in the centre-only centerStaged)
        // fell to the clone branch and were cloned onto the CENTRE panel. Built before ClearStaged and the
        // neighbour promote, while every staged row still carries its StagedPhoto at stagedGen.
        var newGenPanelByPosition = (await db.WallPanels
                .Where(p => p.WallId == wallId && p.Generation == stagedGen && p.StagedPhoto != null)
                .Select(p => new { p.Id, p.Col, p.Row })
                .ToListAsync())
            .ToDictionary(p => (p.Col, p.Row), p => p.Id);

        // Twin lookup spanning EVERY updated panel's staged detections, not just the centre: a co-updated
        // neighbour's old hold twin-matches a fresh detection on ITS OWN panel (the per-panel pass in
        // BuildSessionAsync produces that proposal), so it promotes that twin IN PLACE instead of cloning.
        // Paired with PromoteNeighboursAsync keeping the fresh detections, the centre-only lookup used to
        // clone every neighbour old AND keep its detection — doubling every co-updated neighbour hold.
        var updatedPanelIds = newGenPanelByPosition.Values.ToHashSet();
        var stagedTwins = await db.Holds
            .Where(h => h.Generation == stagedGen && h.WallPanelId != null
                && updatedPanelIds.Contains(h.WallPanelId.Value))
            .ToDictionaryAsync(h => h.Id);

        // Archive the outgoing photo before the generation is bumped: the one its centre holds sit on.
        if (await LoadRetiringCentrePhotoAsync(db, wall) is { } retiring)
        {
            db.WallResets.Add(new WallReset
            {
                WallId = wall.Id,
                Generation = oldGen,
                PreviousPhoto = retiring.Photo,
                PreviousPhotoContentType = retiring.ContentType,
                ResetByUserId = user.Id,
            });
        }

        // CENTRE carryover (immutable generations): retain the old gen-N rows, promote/clone distinct
        // gen-N+1 rows, re-point the memberships on the re-shot holds, and record the lineage links.
        // Returns the staged centre holds that went live — now an identity set, since a promoted twin
        // keeps its own id.
        var lookOver = new LookOverPromoteInputs(confirmation, movePlan, stagedTwins, liveUpdatedPanelIds, await LoadStagedPhotoSizesAsync(db, updatedPanelIds));
        var survivingCenterStaged = await CarryCentreHoldsAsync(
            db, wallId, centerPanel, newGen, oldHolds, stagedTwins, centerStaged, confirmation,
            confirmation.CarriedWarpPositions, confirmation.CarriedWarpShapes, panelPositions,
            newGenPanelByPosition, await WithOldPhotoSizesAsync(db, lookOver.PhotoSizes, oldHolds), movePlan, user.Id, lookOver.CardMarked);

        if (fullRevision)
        {
            await ArchiveBouldersForFullRevisionAsync(db, wallId, oldGen);
        }

        // Blind carries on a panel whose photo could not be aligned sit at their OLD coordinates: flag them.
        await FlagUnalignedCarriesAsync(db, wallId);

        // Centre panel goes live at (0,0).
        await WallMarkerObservationPromotion.PromoteStagedAsync(db, centerPanel.Id, newGen);
        centerPanel.Photo = centerPanel.StagedPhoto;
        db.CarryStagedPhotoHash(centerPanel);
        centerPanel.PhotoContentType = centerPanel.StagedPhotoContentType;
        ClearStaged(centerPanel);

        var linkLedger = new HoldLinkLedger(lookOver.LinkClashes);
        await PromoteNeighboursAsync(db, wallId, stagedGen, newGen, centerPanel.Id, survivingCenterStaged, confirmation, user.Id, linkLedger);

        // Project the wall's EXISTING cross-panel links onto the successors, after both halves have run:
        // the carry's lineage rows and the neighbours' new links are all pending by now, and the holds a
        // neighbour removal discarded have already had their links cleared. Without this a promote left
        // every link pointing at retained gen-N rows, i.e. wiped the wall's link set outright.
        await CarryHoldLinksAsync(db, wallId, carriedScopeHoldIds, linkLedger);

        // The optional shape step's reviewed outlines, last so they win over the carry's warped ones.
        var reshaped = await ApplyShapeDecisionsAsync(db, wallId, newGen);

        wall.Photo = centerPanel.Photo;
        db.CarryHashFrom(centerPanel, nameof(WallPanel.Photo), nameof(WallPanel.PhotoSha256), wall, nameof(Wall.PhotoSha256), wall.Photo);
        wall.PhotoContentType = centerPanel.PhotoContentType;
        wall.CurrentGeneration = newGen;
        wall.KeptHoldsGeneration = newGen;
        wall.LastResetAt = DateTimeOffset.UtcNow;

        // What nobody answered stays with the wall for the look-over, read before the session closes.
        await RecordLookOverAsync(db, wall, newGen, lookOver);
        if (onlyFirstSetup)
        {
            // Nobody saw these holds before they went live: the wall says so until somebody has looked over them.
            wall.LookOverPendingSince ??= DateTimeOffset.UtcNow;
            wall.LookOverGeneration = newGen;
        }

        // The session becomes history in the SAME transaction as the promote: a committed update must
        // never leave an open session behind, or the wall would look permanently "in progress" and the
        // next StageAsync would refuse. Its decision rows stay as the record of what was applied.
        await WallUpdateSessions.CloseOpenAsync(db, wallId, WallUpdateSessionStatus.Promoted, user.Id);

        var promoted = WallUpdateRecorder.Capture(db, undoRecord, logger);
        await WallVersionLock.SaveWallFirstAsync(db, wallId);
        await FlagForDiscardedDetectionsAsync(db, wall, newGen);
        await ProposeNewHoldColorsAfterPromoteAsync(db, wallId, newGen);
        await SyncLinkedHoldsAfterPromoteAsync(db, wallId);
        await WallUpdateRecorder.FinishAsync(db, undoRecord, promoted, logger);

        // Seal the batch now that the update is a complete, closed unit: the next update on this wall opens
        // a fresh batch instead of appending to this one. Sealing after the successful SaveChanges means a
        // failed promote leaves the batch OPEN, so a retry resumes it rather than orphaning the staging.
        if (changeJournal is not null)
        {
            await changeJournal.SealWallUpdateBatchAsync(wallId);
        }

        // Reviewed outlines kept their facet position; their size, footprint and protrusion are redone
        // off the request, against the now-committed generation.
        if (reshaped.Count > 0)
        {
            refinementQueue?.Enqueue(wallId, reshaped);
        }

        logger.LogInformation(
            "Big update promoted on wall {WallId} by {UserId}: generation {Old}->{New}", wallId, user.Id, oldGen, newGen);
    }

    /// <summary>
    /// The carried links are all in place and the new generation is current: apply rule 2 to them (defaults fill from the
    /// twin, explicit disagreements go to the wall's winner panel). A panel the update left out is only read, as the undo
    /// would not restore it. Runs inside the still-open wall-update batch. The promote is already committed, so a failure
    /// here only logs.
    /// </summary>
    private async Task SyncLinkedHoldsAfterPromoteAsync(BlocwerkDbContext db, Guid wallId)
    {
        try
        {
            var sync = await LinkedHoldSync.ReconcileAsync(db, wallId, keepLeftOut: true);
            if (sync.Any)
            {
                await db.SaveChangesAsync();
                LinkedHoldSyncLog.Write(logger, wallId, sync, "post-promote sync");
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Linked-hold sync after the promote of wall {WallId} failed.", wallId);
        }
    }

    /// <summary>
    /// Brings every non-centre staged panel live, promotes its staged holds to the new generation,
    /// applies the user's removals, and creates the confirmed hold links. A promoted staged centre hold
    /// now keeps its own id (it IS the live row), so a neighbour link resolves directly to its centre
    /// end — kept only when that centre hold went live, dropped when it was discarded. No SaveChanges:
    /// the caller commits atomically.
    /// </summary>
    private async Task PromoteNeighboursAsync(
        BlocwerkDbContext db,
        Guid wallId,
        int stagedGen,
        int newGen,
        Guid centerPanelId,
        IReadOnlySet<Guid> survivingCenterStaged,
        BigUpdateConfirmation confirmation,
        Guid userId,
        HoldLinkLedger ledger)
    {
        var panels = await db.WallPanels
            .Where(p => p.WallId == wallId && p.Generation == stagedGen
                && p.StagedPhoto != null && p.Id != centerPanelId)
            .ToListAsync();
        var linkSetByPanel = confirmation.Neighbours.ToDictionary(n => n.PanelId);

        foreach (var panel in panels)
        {
            var stagedHolds = await db.Holds
                .Where(h => h.WallPanelId == panel.Id && h.Generation == stagedGen)
                .ToListAsync();
            foreach (var hold in stagedHolds)
            {
                // A staged detection the carry already consumed as an old hold's twin is live in place
                // (promoted by AdvanceCarriedHoldAsync). Promote only the NON-twin fresh detections here —
                // mirroring how ReconcileNewCentreHolds skips consumed centre twins — so a neighbour hold
                // is never both carried (in place) and independently re-promoted. Every gen-N+1 hold on the
                // panel appears exactly once.
                if (survivingCenterStaged.Contains(hold.Id))
                {
                    continue;
                }

                hold.Generation = newGen;
            }

            await WallMarkerObservationPromotion.PromoteStagedAsync(db, panel.Id, newGen);
            panel.Photo = panel.StagedPhoto;
            db.CarryStagedPhotoHash(panel);
            panel.PhotoContentType = panel.StagedPhotoContentType;
            ClearStaged(panel);

            if (!linkSetByPanel.TryGetValue(panel.Id, out var linkSet))
            {
                continue;
            }

            var removed = RemovableNeighbourHoldIds(db, wallId, linkSet);
            await AddNeighbourLinksAsync(db, wallId, linkSet, removed, survivingCenterStaged, userId, ledger);
            await DeleteHoldsAsync(db, wallId, removed);
        }
    }

    /// <summary>
    /// Adds a neighbour panel's confirmed links, the sure ones first: a link that would give a hold a second link to one
    /// photo is left out and the look-over asks about the one made (<see cref="HoldLinkLedger"/>). No SaveChanges.
    /// </summary>
    private static async Task AddNeighbourLinksAsync(
        BlocwerkDbContext db,
        Guid wallId,
        NeighbourLinkSet linkSet,
        IReadOnlySet<Guid> removed,
        IReadOnlySet<Guid> survivingCenterStaged,
        Guid userId,
        HoldLinkLedger ledger)
    {
        // link.NeighborHoldId is a staged CENTRE hold, which IS its own live row now: keep the
        // link only if that centre hold went live; drop it if the centre hold was discarded.
        var links = linkSet.Links
            .Where(l => !removed.Contains(l.NewHoldId) && survivingCenterStaged.Contains(l.NeighborHoldId))
            .OrderBy(l => l.Unsure)
            .ToList();
        await ledger.LearnPanelsAsync(db, links.SelectMany(l => new[] { l.NeighborHoldId, l.NewHoldId }));
        foreach (var link in links)
        {
            var kind = link.Moved ? HoldLinkKind.Moved : HoldLinkKind.Same;
            if (!ledger.TryAdd((link.NeighborHoldId, link.NewHoldId), null, kind))
            {
                continue;
            }

            db.HoldLinks.Add(new HoldLink
            {
                WallId = wallId,
                HoldAId = link.NeighborHoldId,
                HoldBId = link.NewHoldId,
                Kind = kind,
                CreatedByUserId = userId,
            });
        }
    }

    /// <inheritdoc/>
    public async Task DiscardAsync(Guid wallId, Guid? expectedSessionId = null)
    {
        var user = await currentUserService.GetCurrentUserAsync();
        await using var db = await dbContextFactory.CreateDbContextAsync();
        db.CurrentUserId = user.Id;
        await WallAdminGuard.EnsureWallAdminAsync(db, wallId, user.Id, CancellationToken.None);

        // Same identity rule as the promote, for the same reason in reverse: a stale circuit's Discard
        // would delete the staged panels of the update that REPLACED the one it is looking at.
        await WallUpdateSessions.EnsureCurrentAsync(db, wallId, expectedSessionId);

        var wall = await db.Walls.FirstOrDefaultAsync(w => w.Id == wallId)
            ?? throw new UserFacingException("Wall not found");

        // Record the staged-row DELETEs into (and then seal) the same open wall-update batch the run
        // opened, so a discarded staging is a closed, net-zero unit — its staging INSERTs and these
        // DELETEs cancel out — that cannot be resumed and leaves no dangling open batch or orphan staged
        // holds in the journal. Null in unit tests; the delete behaviour below is unchanged either way.
        using (FeedAudienceScope.Begin(FeedAudience.Setters))
        using (FeedScope.Begin(wallId, ChangeJournal.WallUpdateBatchLabel))
        using (changeJournal?.BeginWallUpdateBatch(wallId))
        {
            await DiscardStagedAsync(db, wallId, wall.CurrentGeneration + 1);
            await WallUpdateSessions.CloseOpenAsync(db, wallId, WallUpdateSessionStatus.Discarded, user.Id);
            await db.SaveChangesAsync();
        }

        if (changeJournal is not null)
        {
            await changeJournal.SealWallUpdateBatchAsync(wallId);
        }

        logger.LogInformation("Big update discarded on wall {WallId} by {UserId}", wallId, user.Id);
    }

    /// <summary>
    /// Deletes the update-staged panels at <paramref name="stagedGen"/> and their staged holds. Holds
    /// go first because Hold→WallPanel is SetNull: deleting the panel first would strand its staged
    /// holds on the wall instead of removing them. No SaveChanges — the caller commits.
    /// </summary>
    private static async Task DiscardStagedAsync(BlocwerkDbContext db, Guid wallId, int stagedGen)
    {
        var panelIds = await db.WallPanels
            .Where(p => p.WallId == wallId && p.Generation == stagedGen && p.StagedPhoto != null)
            .Select(p => p.Id)
            .ToListAsync();
        if (panelIds.Count == 0)
        {
            return;
        }

        var holds = await db.Holds.Where(h => h.WallPanelId != null && panelIds.Contains(h.WallPanelId.Value)).ToListAsync();

        // Staged holds carry neither memberships nor lineage today; clearing defensively costs one
        // query each and keeps the discard from becoming a rollback the day that stops being true.
        // Memberships are left alone deliberately: a staged hold a boulder points at is a bug, and
        // the Restrict FK should surface it rather than quietly retire the boulder.
        await HoldDeletion.PrepareHoldsForDeleteAsync(
            db, holds.Select(h => h.Id).ToList(), HoldDeleteBoulderPolicy.LeaveUntouched);
        db.Holds.RemoveRange(holds);
        var panels = await db.WallPanels.Where(p => panelIds.Contains(p.Id)).ToListAsync();
        db.WallPanels.RemoveRange(panels);
    }

    private static void ClearStaged(WallPanel panel)
    {
        panel.StagedPhoto = null;
        panel.StagedPhotoContentType = null;
        panel.StagedAt = null;
        panel.StagedByUserId = null;
    }

    private static (List<MatcherHold> Holds, Guid[] IndexToGuid) BuildMatcherHolds(IReadOnlyList<Hold> holds)
    {
        var matcher = new List<MatcherHold>(holds.Count);
        var index = new Guid[holds.Count];
        for (var i = 0; i < holds.Count; i++)
        {
            var h = holds[i];
            index[i] = h.Id;

            // Pass the custom outline (when present) as ABSOLUTE normalized vertices: ShapePoints are
            // centre-relative offsets, so the absolute vertex is (X + Dx, Y + Dy). Lets the matcher warp
            // the polygon onto the new image. Holds with no/degenerate outline stay plain circles (null).
            IReadOnlyList<(double X, double Y)>? shape = h.ShapePoints is { Count: >= 3 }
                ? h.ShapePoints.Select(sp => (h.X + sp.Dx, h.Y + sp.Dy)).ToList()
                : null;
            matcher.Add(new MatcherHold(i, h.X, h.Y, h.Radius, Shape: shape));
        }

        return (matcher, index);
    }

    private static HoldOverlapDirection DirectionFromNeighbor(int neighborCol, int neighborRow, int col, int row)
    {
        if (neighborCol < col)
        {
            return HoldOverlapDirection.Right;
        }

        if (neighborCol > col)
        {
            return HoldOverlapDirection.Left;
        }

        if (neighborRow < row)
        {
            return HoldOverlapDirection.Down;
        }

        return HoldOverlapDirection.Up;
    }

    /// <summary>
    /// The grid position one step from (<paramref name="col"/>,<paramref name="row"/>) toward the centre
    /// (0,0): reduce the column toward zero first, then the row. Only meaningful for a non-centre panel;
    /// used by the center-first rule to find the more-central neighbour that must be updated alongside it.
    /// </summary>
    private static (int Col, int Row) StepTowardCentre(int col, int row)
    {
        if (col > 0)
        {
            return (col - 1, row);
        }

        if (col < 0)
        {
            return (col + 1, row);
        }

        if (row > 0)
        {
            return (col, row - 1);
        }

        return (col, row + 1);
    }

    /// <summary>
    /// The grid positions re-photographed in THIS update: the staged panels at <paramref name="stagedGen"/>.
    /// A subset promote touches only holds and boulders on these positions; panels not re-shot are left
    /// entirely at their current generation. The centre (0,0) is always among them (the center-first rule
    /// in <see cref="StageAsync"/> guarantees it), so the carryover always has a centre anchor.
    /// </summary>
    internal static async Task<HashSet<(int Col, int Row)>> LoadUpdatedPositionsAsync(
        BlocwerkDbContext db, Guid wallId, int stagedGen)
    {
        var positions = await db.WallPanels
            .Where(p => p.WallId == wallId && p.Generation == stagedGen && p.StagedPhoto != null)
            .Select(p => new { p.Col, p.Row })
            .ToListAsync();
        return positions.Select(p => (p.Col, p.Row)).ToHashSet();
    }

    /// <summary>Every panel of the wall by id → its grid position, for resolving a hold's (Col,Row).</summary>
    internal static async Task<Dictionary<Guid, (int Col, int Row)>> LoadPanelPositionsAsync(
        BlocwerkDbContext db, Guid wallId)
    {
        var panels = await db.WallPanels
            .Where(p => p.WallId == wallId)
            .Select(p => new { p.Id, p.Col, p.Row })
            .ToListAsync();
        return panels.ToDictionary(p => p.Id, p => (p.Col, p.Row));
    }
}
