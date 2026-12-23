using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Detection.Outlines;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Feed;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.HoldStacks;
using Blocwerk.Core.Moderation;
using Blocwerk.Core.Public;
using Blocwerk.Core.Telemetry;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services;

public partial class WallService : IWallService
{
    /// <summary>The refusal when a user already owns as many walls as <see cref="WallCreationOptions.MaxOwnedPerUser"/> allows.</summary>
    public const string WallLimitMessage = "You already own as many walls as one account may. Delete one you no longer use first.";

    /// <summary>The refusal when somebody tries to change the wall owner's role.</summary>
    public const string OwnerRoleMessage = "The wall owner's role can't be changed.";

    /// <summary>The refusal when an admin tries to give up their own admin role.</summary>
    public const string SelfRoleMessage = "You can't take your own admin role away. Ask another admin.";

    private readonly Access.PublicWallsSwitch publicWalls;

    private readonly HoldSearchJobs? jobs;

    private readonly Microsoft.Extensions.DependencyInjection.IServiceScopeFactory? scopes;

    private readonly WallCreationOptions creationOptions;

    private readonly IDbContextFactory<BlocwerkDbContext> _dbContextFactory;

    private readonly ICurrentUserService _currentUserService;

    private readonly IHoldDetectionService _holdDetectionService;

    private readonly IActivityLogService _activityLogService;

    private readonly ILogger<WallService> _logger;

    private readonly IKioskContext? _kioskContext;

    private readonly IPushNotificationService? _pushNotificationService;

    private readonly IChangeJournal? _changeJournal;

    private readonly IHoldEnrichmentService? holdEnrichment;

    private readonly IHoldRefinementQueue? refinementQueue;

    private readonly IBetaVideoStorage? clipStorage;

    /// <summary>Creates the service.</summary>
    /// <remarks>
    /// <c>kioskContext</c> is optional: hosts without an HTTP layer (tests, tooling) never register
    /// one, which simply means "never a kiosk". The stamped
    /// <see cref="BlocwerkDbContext.KioskWallId"/> is the second source the guards read, so a
    /// missing context is not a missing restriction — see <see cref="KioskGuard"/>.
    /// </remarks>
    public WallService(
        IDbContextFactory<BlocwerkDbContext> dbContextFactory,
        ICurrentUserService currentUserService,
        IHoldDetectionService holdDetectionService,
        IActivityLogService activityLogService,
        ILogger<WallService> logger,
        IKioskContext? kioskContext = null,
        IPushNotificationService? pushNotificationService = null,
        IChangeJournal? changeJournal = null,
        IHoldEnrichmentService? holdEnrichment = null,
        IHoldRefinementQueue? refinementQueue = null,
        WallCreationOptions? creationOptions = null, HoldSearchJobs? searchJobs = null,
        Microsoft.Extensions.DependencyInjection.IServiceScopeFactory? scopeFactory = null,
        Access.PublicWallsSwitch? publicWalls = null,
        IBetaVideoStorage? clipStorage = null)
    {
        this.clipStorage = clipStorage;
        this.publicWalls = publicWalls ?? Access.PublicWallsSwitch.Off;
        jobs = searchJobs;
        scopes = scopeFactory;
        this.refinementQueue = refinementQueue;
        this.creationOptions = creationOptions ?? new WallCreationOptions();
        _dbContextFactory = dbContextFactory;
        _currentUserService = currentUserService;
        _holdDetectionService = holdDetectionService;
        _activityLogService = activityLogService;
        _logger = logger;
        _kioskContext = kioskContext;
        _pushNotificationService = pushNotificationService;
        _changeJournal = changeJournal;
        this.holdEnrichment = holdEnrichment;
    }

    /// <summary>
    /// The id to filter a READ of <paramref name="wallId"/> by: the signed-in user, or
    /// <see cref="Guid.Empty"/> for the one anonymous caller that is allowed to look — a registered
    /// kiosk tablet, on its own wall, with nobody picked yet.
    /// </summary>
    /// <remarks>
    /// <see cref="Guid.Empty"/> opens the membership half of the wall query filter, exactly as a
    /// share-token read does. It does NOT open the kiosk half: every context this service creates is
    /// stamped with the tablet's wall by <c>KioskScopedDbContextFactory</c>, so the read stays pinned
    /// to that one wall whatever id is passed in here. Any other anonymous caller still throws, and
    /// the page above still sends them to sign in.
    /// </remarks>
    private async Task<Guid> ResolveViewerIdAsync(Guid wallId)
    {
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            return user.Id;
        }
        catch (UnauthorizedAccessException) when (KioskViewing.AllowsAnonymousViewOf(_kioskContext, wallId))
        {
            return Guid.Empty;
        }
    }

    /// <summary>
    /// Loads the wall's non-archived boulders with their creator and holds into the context, so EF fix-up
    /// fills <c>wall.Boulders</c> (and each boulder's <c>Wall</c>, <c>CreatedBy</c>, <c>BoulderHolds</c>).
    /// Drafts only when <paramref name="includeDrafts"/>: they belong to the wall's members, never to a
    /// share-token or anonymous-kiosk viewer, and every consumer of <c>wall.Boulders</c> (the 3D view's
    /// highlighted boulder, the wall page's count) would otherwise hand them on.
    /// </summary>
    private static async Task LoadActiveBouldersAsync(BlocwerkDbContext db, Guid wallId, bool includeDrafts)
    {
        await db.Boulders
            .Where(b => b.WallId == wallId && !b.IsArchived && (includeDrafts || !b.IsDraft))
            .Include(b => b.CreatedBy)
            .Include(b => b.BoulderHolds)
            .AsSplitQuery()
            .ToListAsync();
    }

    // Last of all, and detached: the stand-ins are for showing and must never be saved.
    private async Task MaskSettersAsync(BlocwerkDbContext db, Wall wall, bool shareLink)
    {
        if (await PublicWallSetters.ApplyAsync(db, wall.Id, _kioskContext, shareLink, _currentUserService))
        {
            var boulders = wall.Boulders.ToList();
            db.ChangeTracker.AutoDetectChangesEnabled = false;
            await PublicWallSetters.MaskAsync(db, wall.Id, boulders);
        }
    }

    public async Task<Wall?> GetWallAsync(Guid wallId)
    {
        using var op = BlocwerkMetrics.TimeOperation("Wall.Get", wallId);
        try
        {
            var viewerId = await ResolveViewerIdAsync(wallId);
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = viewerId;
            // The wall row WITHOUT its photo blobs (~10 MB each): materialising the whole entity and nulling
            // the bytes afterwards still pulled them out of Postgres on every page load. The slim row is
            // attached so the explicit loads below fix up Members/Holds/Boulders exactly like Include did.
            var wall = await db.Walls
                .Where(wl => wl.Id == wallId)
                .WithoutPhotos()
                .FirstOrDefaultAsync();
            if (wall is null)
            {
                return null;
            }

            db.Attach(wall);
            var currentGeneration = wall.CurrentGeneration;

            // Live holds are a PER-PANEL fact, not a per-wall one: after a subset (per-panel) promote the
            // wall generation bumps but the panels left untouched — and their holds — stay at the old
            // generation, so a bare "== CurrentGeneration" window drops them and the schematic/border
            // views lose those holds. The live set is the holds parented to the LATEST live panel per
            // position (spanning generations after a subset promote), plus the legacy centre-photo holds
            // (null panel, live at CurrentGeneration), plus the in-flight staged holds (CurrentGeneration
            // + 1) the review overlay needs. Superseded old panel rows are excluded by the live-panel set.
            var livePanelIds = await LoadLivePanelIdsAsync(db, wallId);

            await db.WithoutHidden(db.WallMembers.Where(m => m.WallId == wallId)).ToListAsync();
            await db.Holds
                .Where(h => h.WallId == wallId
                    && ((h.WallPanelId != null && livePanelIds.Contains(h.WallPanelId.Value))
                        || (h.WallPanelId == null && h.Generation == currentGeneration)
                        || h.Generation == currentGeneration + 1))
                .ToListAsync();

            // Guid.Empty is the anonymous kiosk: it reads like a share viewer, so it gets no drafts.
            await LoadActiveBouldersAsync(db, wallId, includeDrafts: viewerId != Guid.Empty);
            if (viewerId == Guid.Empty)
            {
                await MaskSettersAsync(db, wall, shareLink: false);
            }

            return wall;
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    public async Task<List<Wall>> GetMyWallsAsync()
    {
        using var op = BlocwerkMetrics.TimeOperation("Wall.GetMyWalls");
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = user.Id;

            // Single collection include (Members) so AsNoTracking is safe here — no reliance on
            // identity resolution the way GetWallAsync has (it includes Boulders twice).
            // Slim rows (no photo blobs) with the members loaded separately and attached by hand: a
            // projection cannot Include, and nothing here is tracked.
            var walls = await db.Walls
                .AsNoTracking()
                .WithoutPhotos()
                .ToListAsync();

            var wallIds = walls.Select(w => w.Id).ToList();
            var members = await db.WithoutHidden(db.WallMembers.AsNoTracking().Where(m => wallIds.Contains(m.WallId)))
                .ToListAsync();
            foreach (var w in walls)
            {
                w.Members = members.Where(m => m.WallId == w.Id).ToList();
            }

            return walls;
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    public async Task<Wall> UpdateWallAsync(Guid wallId, string name, string? description, int? angle = null)
    {
        using var op = BlocwerkMetrics.TimeOperation("Wall.Update", wallId);
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = user.Id;
            await WallAdminGuard.EnsureWallAdminAsync(db, wallId, user.Id, CancellationToken.None);

            var wall = await db.Walls.FirstOrDefaultAsync(w => w.Id == wallId);
            if (wall == null)
            {
                _logger.LogWarning("Wall {WallId} not found for update by {UserId}", wallId, user.Id);
                throw new InvalidOperationException("Wall not found");
            }

            ProhibitedWordList.EnsureAllowedChange(name, wall.Name);
            ProhibitedWordList.EnsureAllowedChange(description, wall.Description);
            wall.Name = name;
            wall.Description = description;
            if (angle.HasValue)
            {
                wall.Angle = angle.Value;
            }

            await db.SaveChangesAsync();
            _logger.LogInformation("Wall {WallId} updated by {UserId}", wall.Id, user.Id);
            return wall;
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    public async Task DeleteWallAsync(Guid wallId)
    {
        using var op = BlocwerkMetrics.TimeOperation("Wall.Delete", wallId);
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = user.Id;

            // Irreversible and it takes the whole wall with it, so it is never done from the wall
            // tablet, whoever is picked on it.
            KioskGuard.EnsureNotKiosk(_kioskContext, db, "Deleting a wall");

            var wall = await db.Walls.FirstOrDefaultAsync(w => w.Id == wallId && w.OwnerId == user.Id);
            if (wall == null)
            {
                _logger.LogWarning("Wall {WallId} not found or {UserId} is not owner for delete", wallId, user.Id);
                throw new InvalidOperationException("Wall not found or not owner");
            }

            db.Walls.Remove(wall);
            await ClipsOfDeletedBoulders.SaveAsync(db, clipStorage, _logger);
            _logger.LogInformation("Wall {WallId} deleted by {UserId}", wallId, user.Id);
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    public async Task<Hold> MarkHoldModifiedAsync(Guid holdId)
    {
        using var op = BlocwerkMetrics.TimeOperation("Wall.MarkHoldModified");
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = user.Id;

            var hold = await db.Holds.FirstOrDefaultAsync(h => h.Id == holdId);
            if (hold == null)
            {
                _logger.LogWarning("Hold {HoldId} not found for mark-modified by {UserId}", holdId, user.Id);
                throw new InvalidOperationException("Hold not found");
            }

            await WallAdminGuard.EnsureWallEditorAsync(db, hold.WallId, user.Id, CancellationToken.None);

            // Mirror image of RestoreBouldersForUnchangedHoldAsync: this (more central) panel is ground
            // truth for the same physical hold on more peripheral panels, so a CHANGED verdict has to
            // carry outward exactly as the UNCHANGED one already does. Without it a hold ends up flagged
            // on one panel and clean on its twin, and the editor's "a nearer-centre panel's verdict
            // carries to its overlap twins" is only half true.
            var flaggedHoldIds = await FlagHoldAndPeripheralTwinsAsync(db, hold);

            // The twins' boulders are flagged too. It is ONE physical hold that moved: whichever panel's
            // copy a boulder happens to reference (the reconciler can attach either), its geometry is
            // equally stale, and the restore path already un-flags boulders that reference any settled
            // twin — flagging only the clicked copy's boulders would make that inverse un-flag boulders
            // nothing ever flagged.
            var affectedBoulders = (await db.BoulderHolds
                .Where(bh => flaggedHoldIds.Contains(bh.HoldId))
                .Select(bh => bh.Boulder)
                .Where(b => !b.IsArchived)
                .ToListAsync())
                .DistinctBy(b => b.Id)
                .ToList();

            foreach (var b in affectedBoulders)
            {
                b.NeedsReview = true;
            }

            await db.SaveChangesAsync();
            BlocwerkMetrics.RecordHoldUpdated(hold.WallId, "modified");
            await _activityLogService.LogAsync(hold.WallId, null, ActivityType.HoldMarkedModified,
                $"{affectedBoulders.Count} boulder(s) flagged for review");
            _logger.LogInformation("Hold {HoldId} on wall {WallId} marked modified by {UserId}, {ReviewCount} boulder(s) flagged for review", holdId, hold.WallId, user.Id, affectedBoulders.Count);
            return hold;
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    public async Task<int> RestoreBouldersForUnchangedHoldAsync(Guid holdId, CancellationToken ct = default)
    {
        using var op = BlocwerkMetrics.TimeOperation("Wall.RestoreBouldersForUnchangedHold");
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync(ct);
            db.CurrentUserId = user.Id;

            var hold = await db.Holds.FirstOrDefaultAsync(h => h.Id == holdId, ct);
            if (hold == null)
            {
                _logger.LogWarning("Hold {HoldId} not found for restore-unchanged by {UserId}", holdId, user.Id);
                throw new InvalidOperationException("Hold not found");
            }

            await WallAdminGuard.EnsureWallEditorAsync(db, hold.WallId, user.Id, ct);

            // Marking this hold unchanged confirms it did not move. On a big wall the same physical hold
            // also appears on more peripheral panels as linked twins, and this (more central) panel is
            // ground truth for them — settle those twins too so the verdict propagates from the centre
            // outward. clearedHolds = this hold plus those twins.
            var peripheralTwinIds = await GetPeripheralTwinIdsAsync(db, hold);
            var confirmedUnchanged = new HashSet<Guid>(peripheralTwinIds) { holdId };

            var clearedHolds = await db.Holds
                .Where(h => confirmedUnchanged.Contains(h.Id))
                .ToListAsync(ct);
            foreach (var cleared in clearedHolds)
            {
                cleared.KeptUnconfirmedGeneration = null;
                cleared.NeedsReview = false;
            }

            // Candidate boulders: historic ones that reference this hold or any of its settled twins.
            var candidates = await db.Boulders
                .Include(b => b.BoulderHolds)
                .Where(b => b.IsHistoric && b.BoulderHolds.Any(bh => confirmedUnchanged.Contains(bh.HoldId)))
                .ToListAsync(ct);

            // Every hold still present on this wall — used to test each boulder's completeness.
            var existingHoldIds = (await db.Holds
                .Where(h => h.WallId == hold.WallId)
                .Select(h => h.Id)
                .ToListAsync(ct))
                .ToHashSet();

            // Holds on this wall STILL flagged as modified, excluding the ones we just settled (the DB
            // query can't see those unsaved changes yet). A boulder referencing any of these genuinely
            // changed on some OTHER hold; restoring it would present stale geometry as current, so it
            // must stay historic even though these holds are unchanged.
            var stillModifiedHoldIds = (await db.Holds
                .Where(h => h.WallId == hold.WallId && h.NeedsReview && !confirmedUnchanged.Contains(h.Id))
                .Select(h => h.Id)
                .ToListAsync(ct))
                .ToHashSet();

            var restored = 0;
            var skipped = 0;
            foreach (var boulder in candidates)
            {
                // Restore only when EVERY hold the boulder references still exists AND none of them is
                // still flagged modified — i.e. all of the boulder's holds are confirmed unchanged.
                var allHoldsExist = boulder.BoulderHolds.All(bh => existingHoldIds.Contains(bh.HoldId));
                var anyStillModified = boulder.BoulderHolds.Any(bh => stillModifiedHoldIds.Contains(bh.HoldId));
                if (allHoldsExist && !anyStillModified)
                {
                    boulder.IsHistoric = false;
                    boulder.NeedsReview = false;
                    restored++;
                }
                else
                {
                    skipped++;
                }
            }

            await db.SaveChangesAsync(ct);
            _logger.LogInformation(
                "Hold {HoldId} on wall {WallId} marked unchanged by {UserId}: {Restored} boulder(s) restored, {Skipped} skipped; {Twins} peripheral twin(s) settled",
                holdId, hold.WallId, user.Id, restored, skipped, peripheralTwinIds.Count);
            return restored;
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    public async Task MergeVirtualHoldAsync(Guid virtualHoldId, Guid actualHoldId, CancellationToken ct = default)
    {
        using var op = BlocwerkMetrics.TimeOperation("Wall.MergeVirtualHold");
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync(ct);
            db.CurrentUserId = user.Id;

            if (virtualHoldId == actualHoldId)
            {
                throw new InvalidOperationException("A hold cannot be merged into itself");
            }

            var virtualHold = await db.Holds.FirstOrDefaultAsync(h => h.Id == virtualHoldId, ct);
            if (virtualHold == null)
            {
                _logger.LogWarning("Virtual hold {VirtualHoldId} not found for make-actual merge by {UserId}", virtualHoldId, user.Id);
                throw new InvalidOperationException("Virtual hold not found");
            }

            await WallAdminGuard.EnsureWallEditorAsync(db, virtualHold.WallId, user.Id, ct);

            if (!virtualHold.IsVirtual)
            {
                throw new InvalidOperationException("Selected hold is not virtual");
            }

            var actualHold = await db.Holds.FirstOrDefaultAsync(h => h.Id == actualHoldId, ct);
            if (actualHold == null)
            {
                _logger.LogWarning("Target hold {ActualHoldId} not found for make-actual merge by {UserId}", actualHoldId, user.Id);
                throw new InvalidOperationException("Target hold not found");
            }

            if (virtualHold.WallId != actualHold.WallId)
            {
                throw new InvalidOperationException("Holds belong to different walls");
            }

            // The virtual hold is the survivor: boulders already point at it, so keeping its
            // Id preserves every BoulderHold link. Adopt the detected hold's geometry and look.
            virtualHold.X = actualHold.X;
            virtualHold.Y = actualHold.Y;
            virtualHold.Radius = actualHold.Radius;
            virtualHold.ShapePoints = actualHold.ShapePoints?
                .Select(sp => new ShapePoint { Dx = sp.Dx, Dy = sp.Dy })
                .ToList();
            virtualHold.ShapeHoles = ShapePoint.CloneRings(actualHold.ShapeHoles);
            if (!string.IsNullOrEmpty(actualHold.Color))
            {
                virtualHold.Color = actualHold.Color;
                virtualHold.ProposedColor = actualHold.HasProposedColor ? actualHold.Color : null;
            }

            virtualHold.Material = actualHold.Material;
            virtualHold.Category = actualHold.Category;
            virtualHold.IsAutoDetected = actualHold.IsAutoDetected;
            virtualHold.Confidence = actualHold.Confidence;
            virtualHold.IsVirtual = false;

            // The glyph metric fields describe the detected geometry just adopted, so they follow it.
            virtualHold.CopyGlyphMetricsFrom(actualHold);
            virtualHold.NeedsReview = true;

            // Geometry moved, so the panel the geometry belongs to must move with it.
            await AdoptMergedPanelStampAsync(db, virtualHold, actualHold, ct);

            // Re-point any BoulderHold rows off the consumed actual hold onto the survivor so no
            // boulder loses a hold. Detected holds normally have none, but handle it correctly.
            // HoldId is part of the composite key and can't be mutated in place, so we drop the
            // old row and add an equivalent on the survivor, deduped against its existing links.
            var actualLinks = await db.BoulderHolds.Where(bh => bh.HoldId == actualHoldId).ToListAsync(ct);
            var survivorBoulderIds = (await db.BoulderHolds
                    .Where(bh => bh.HoldId == virtualHoldId)
                    .Select(bh => bh.BoulderId)
                    .ToListAsync(ct))
                .ToHashSet();
            foreach (var link in actualLinks)
            {
                if (survivorBoulderIds.Add(link.BoulderId))
                {
                    db.BoulderHolds.Add(new BoulderHold
                    {
                        BoulderId = link.BoulderId,
                        HoldId = virtualHoldId,
                        Type = link.Type,
                        Usage = link.Usage,
                    });
                }

                db.BoulderHolds.Remove(link);
            }

            // The detected hold may carry HoldLink rows (Restrict FK on both hold ends), which would
            // reject the delete below. They are alignment-graph artifacts, safe to drop on a merge.
            var actualHoldLinks = await db.HoldLinks
                .Where(l => l.HoldAId == actualHoldId || l.HoldBId == actualHoldId)
                .ToListAsync(ct);
            db.HoldLinks.RemoveRange(actualHoldLinks);

            // The survivor took the detected hold's place on the photo: what that hold sat on, and what sat on it.
            virtualHold.StackedOnHoldId = actualHold.StackedOnHoldId == virtualHold.Id ? null : actualHold.StackedOnHoldId;
            await HoldStacker.MergeAsync(db, virtualHold, actualHold, ct);
            db.Holds.Remove(actualHold);

            await db.SaveChangesAsync(ct);
            BlocwerkMetrics.RecordHoldUpdated(virtualHold.WallId, "merged");
            await _activityLogService.LogAsync(virtualHold.WallId, null, ActivityType.HoldMerged,
                "virtual hold merged into a detected hold");
            _logger.LogInformation("Virtual hold {VirtualHoldId} merged into actual hold {ActualHoldId} on wall {WallId} by {UserId}", virtualHoldId, actualHoldId, virtualHold.WallId, user.Id);
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    public async Task MergeDuplicateVirtualHoldsAsync(Guid survivorHoldId, Guid duplicateHoldId, CancellationToken ct = default)
    {
        using var op = BlocwerkMetrics.TimeOperation("Wall.MergeDuplicateVirtualHolds");
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync(ct);
            db.CurrentUserId = user.Id;

            var (survivor, duplicate) = await LoadDuplicateVirtualPairAsync(db, survivorHoldId, duplicateHoldId, user.Id, ct);

            // It moves links: one writer of the wall's holds and links at a time, as the merge tool.
            using var wallLock = WallHoldWriteLock.TryAcquire(
                survivor.WallId, "Another update of this wall's holds (a clean-up, a merge or a wall update) is running. Try again in a moment.");

            // Deliberately NO geometry, colour, category or IsVirtual change on the survivor: this is a
            // dedupe of two placeholders for one physical hold, not a promotion to a real hold.
            await AbsorbDuplicateVirtualLinksAsync(db, survivorHoldId, duplicateHoldId, ct);

            // BOTH hold-to-hold relations carry Restrict FKs on BOTH ends, so every row touching the
            // duplicate has to be dealt with before the delete: HoldLink (same physical hold across two
            // panels) and HoldGenerationLink (cross-generation lineage). Neither is dropped — both are
            // curated facts about the physical hold, so they are re-pointed onto the survivor.
            await HoldRelinking.RepointHoldLinksAsync(db, survivorHoldId, duplicateHoldId, ct);
            await HoldRelinking.RepointGenerationLinksAsync(db, survivorHoldId, duplicateHoldId, ct);
            await HoldStacker.MergeAsync(db, survivor, duplicate, ct);

            db.Holds.Remove(duplicate);

            await db.SaveChangesAsync(ct);
            BlocwerkMetrics.RecordHoldUpdated(survivor.WallId, "merged");
            await _activityLogService.LogAsync(survivor.WallId, null, ActivityType.HoldMerged,
                "duplicate virtual hold merged into another virtual hold");
            _logger.LogInformation(
                "Duplicate virtual hold {DuplicateHoldId} merged into virtual hold {SurvivorHoldId} on wall {WallId} by {UserId}",
                duplicateHoldId, survivorHoldId, survivor.WallId, user.Id);
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    /// <summary>
    /// Loads and validates the survivor/duplicate pair for a duplicate-virtual merge: both must
    /// exist, both must be virtual and both must live on the same wall, with the caller an editor.
    /// </summary>
    private static async Task<(Hold Survivor, Hold Duplicate)> LoadDuplicateVirtualPairAsync(
        BlocwerkDbContext db, Guid survivorHoldId, Guid duplicateHoldId, Guid userId, CancellationToken ct)
    {
        if (survivorHoldId == duplicateHoldId)
        {
            throw new InvalidOperationException("A hold cannot be merged into itself");
        }

        var survivor = await db.Holds.FirstOrDefaultAsync(h => h.Id == survivorHoldId, ct);
        if (survivor == null)
        {
            throw new InvalidOperationException("Hold to keep not found");
        }

        await WallAdminGuard.EnsureWallEditorAsync(db, survivor.WallId, userId, ct);

        var duplicate = await db.Holds.FirstOrDefaultAsync(h => h.Id == duplicateHoldId, ct);
        if (duplicate == null)
        {
            throw new InvalidOperationException("Duplicate hold not found");
        }

        if (!survivor.IsVirtual || !duplicate.IsVirtual)
        {
            throw new InvalidOperationException("Both holds must be virtual");
        }

        if (survivor.WallId != duplicate.WallId)
        {
            throw new InvalidOperationException("Holds belong to different walls");
        }

        // Generations are immutable: re-pointing a BoulderHold from a hold on one generation onto a
        // hold on another would silently move a boulder through time. Two rows can only be duplicate
        // placeholders for one physical hold if they stand on the same generation.
        if (survivor.Generation != duplicate.Generation)
        {
            throw new InvalidOperationException("Holds belong to different generations");
        }

        return (survivor, duplicate);
    }

    /// <summary>
    /// Moves every BoulderHold off the duplicate onto the survivor. No boulder may be lost and none
    /// is marked historic: a boulder that only knew the duplicate ends up on the survivor, and a
    /// boulder that knew both keeps a single link whose Type/Usage are reconciled rather than
    /// silently taking the survivor's row.
    /// </summary>
    private static async Task AbsorbDuplicateVirtualLinksAsync(
        BlocwerkDbContext db, Guid survivorHoldId, Guid duplicateHoldId, CancellationToken ct)
    {
        var duplicateLinks = await db.BoulderHolds.Where(bh => bh.HoldId == duplicateHoldId).ToListAsync(ct);
        var survivorLinks = await db.BoulderHolds.Where(bh => bh.HoldId == survivorHoldId).ToListAsync(ct);
        var survivorByBoulder = survivorLinks.ToDictionary(bh => bh.BoulderId);

        foreach (var link in duplicateLinks)
        {
            // (BoulderId, HoldId) is the composite PK, so HoldId can't be mutated in place: the
            // duplicate's row is dropped and an equivalent added on the survivor when it has none.
            if (survivorByBoulder.TryGetValue(link.BoulderId, out var existing))
            {
                var (type, usage) = ReconcileMergedMembership(existing, link);
                existing.Type = type;
                existing.Usage = usage;
            }
            else
            {
                db.BoulderHolds.Add(new BoulderHold
                {
                    BoulderId = link.BoulderId,
                    HoldId = survivorHoldId,
                    Type = link.Type,
                    Usage = link.Usage,
                });
            }

            db.BoulderHolds.Remove(link);
        }
    }

    /// <summary>
    /// Resolves the Type/Usage one boulder keeps when it referenced BOTH merged holds. "Two rows stand
    /// for one physical hold" already has exactly one answer in this codebase —
    /// <see cref="BoulderHoldReconciler"/>, which mirrors <c>BoulderDetail.razor</c>'s twin expansion
    /// (Top &gt; Start &gt; Normal, HandAndFoot &gt; HandOnly &gt; FootOnly) — so the merge asks that
    /// function rather than carrying a second, contradicting precedence of its own. The two rows are
    /// handed over as a linked pair, which is precisely the shape the reconciler collapses.
    /// </summary>
    private static (HoldType Type, HoldUsage Usage) ReconcileMergedMembership(
        BoulderHold survivor, BoulderHold duplicate)
    {
        var reconciled = BoulderHoldReconciler.Reconcile(
            [
                new ReconcilableHold(survivor.HoldId, survivor.Type, survivor.Usage),
                new ReconcilableHold(duplicate.HoldId, duplicate.Type, duplicate.Usage),
            ],
            [new HoldLinkPair(survivor.HoldId, duplicate.HoldId)])[0];

        return (reconciled.Type, ReconcileHoldUsage(survivor.Usage, duplicate.Usage, reconciled.Usage));
    }

    /// <summary>
    /// Usage needs one correction the reconciler cannot make: HandAndFoot is the ENTITY DEFAULT
    /// (<see cref="BoulderHold.Usage"/>) as well as the broadest value, so a row sitting at it is as
    /// likely "never chosen" as "chosen". Taking it as the more prominent value would widen a
    /// deliberately narrowed survivor and hand the boulder a foothold the setter never gave (see
    /// <see cref="Boulder.FootholdMode"/>). A default therefore yields to the other side's deliberate
    /// value; a genuine conflict between two deliberate values falls through to
    /// <paramref name="reconciled"/>, the single repo-wide rule.
    /// </summary>
    private static HoldUsage ReconcileHoldUsage(HoldUsage survivor, HoldUsage duplicate, HoldUsage reconciled)
    {
        if (survivor == duplicate)
        {
            return survivor;
        }

        if (survivor == HoldUsage.HandAndFoot)
        {
            return duplicate;
        }

        if (duplicate == HoldUsage.HandAndFoot)
        {
            return survivor;
        }

        return reconciled;
    }

    public async Task PromoteVirtualHoldAsync(Guid virtualHoldId, CancellationToken ct = default)
    {
        using var op = BlocwerkMetrics.TimeOperation("Wall.PromoteVirtualHold");
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync(ct);
            db.CurrentUserId = user.Id;

            var hold = await db.Holds.FirstOrDefaultAsync(h => h.Id == virtualHoldId, ct);
            if (hold == null)
            {
                _logger.LogWarning("Virtual hold {VirtualHoldId} not found for promote by {UserId}", virtualHoldId, user.Id);
                throw new InvalidOperationException("Virtual hold not found");
            }

            await WallAdminGuard.EnsureWallEditorAsync(db, hold.WallId, user.Id, ct);

            if (!hold.IsVirtual)
            {
                throw new InvalidOperationException("Selected hold is not virtual");
            }

            // Promote in place: the hold keeps its Id, geometry and boulder links untouched.
            hold.IsVirtual = false;

            // Virtual holds created before AddHoldAsync stamped panels carry no panel id; their
            // coordinates are the center photo's, which is exactly where the viewer draws them. Make
            // that explicit now the hold is a real one so the panel-keyed reads can see it too. A hold
            // that already has a panel keeps it, and Generation is left alone (see the helper).
            if (hold.WallPanelId is null)
            {
                hold.WallPanelId = await ResolveCenterPanelStampAsync(db, hold.WallId, ct);
            }

            await db.SaveChangesAsync(ct);
            BlocwerkMetrics.RecordHoldUpdated(hold.WallId, "modified");
            await _activityLogService.LogAsync(hold.WallId, null, ActivityType.HoldMarkedModified,
                "virtual hold promoted to actual");
            _logger.LogInformation("Virtual hold {VirtualHoldId} promoted to actual on wall {WallId} by {UserId}", virtualHoldId, hold.WallId, user.Id);
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    public async Task<List<Hold>> GetHoldsForGenerationAsync(Guid wallId, int generation)
    {
        using var op = BlocwerkMetrics.TimeOperation("Wall.GetHoldsForGeneration", wallId);
        try
        {
            // Same anonymous-kiosk allowance as GetWallAsync: a boulder set on an older generation
            // renders its schematic from that generation's holds, and the tablet must be able to
            // open such a boulder. The membership-filtered wall lookup below is what enforces
            // access, and it stays pinned to the kiosk's own wall.
            var viewerId = await ResolveViewerIdAsync(wallId);
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = viewerId;

            // Holds carry no query filter of their own, so the membership-filtered wall
            // lookup is what enforces access here.
            if (!await db.Walls.AnyAsync(w => w.Id == wallId))
            {
                throw new InvalidOperationException("Wall not found");
            }

            return await db.Holds
                .AsNoTracking()
                .Where(h => h.WallId == wallId && h.Generation == generation)
                .ToListAsync();
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    public async Task<Hold> AddHoldAsync(Guid wallId, double x, double y, double radius, string? color, HoldCategory category = HoldCategory.Hand, List<ShapePoint>? shapePoints = null, bool isVirtual = false, HoldMaterial? material = null, HoldHandType? handType = null, Guid? wallPanelId = null, ShapePoint? pull = null, Guid? productId = null, ShapePoint? squeeze = null)
    {
        using var op = BlocwerkMetrics.TimeOperation("Wall.AddHold", wallId);
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = user.Id;

            // Placing an ACTUAL hold is an editor capability (owner/admin/moderator). Placing a
            // VIRTUAL placeholder hold is a plain member capability used while building a boulder, so
            // it is only gated by wall membership (already enforced by the wall query filter). A
            // virtual hold can become actual only via the editor-gated PromoteVirtualHoldAsync, so
            // exempting virtual creation here grants no editor privilege.
            if (!isVirtual)
            {
                await WallAdminGuard.EnsureWallEditorAsync(db, wallId, user.Id, CancellationToken.None);
            }

            var wall = await db.Walls.FirstOrDefaultAsync(w => w.Id == wallId);
            if (wall == null)
            {
                _logger.LogWarning("Wall {WallId} not found for add hold by {UserId}", wallId, user.Id);
                throw new InvalidOperationException("Wall not found");
            }

            var targetGen = wall.StagedAt != null ? wall.CurrentGeneration + 1 : wall.CurrentGeneration;
            var stamp = await ResolvePanelStampAsync(db, wall, wallPanelId);
            if (stamp is { } panelStamp)
            {
                targetGen = panelStamp.Generation;
            }

            var hold = new Hold
            {
                WallId = wallId,
                WallPanelId = stamp?.PanelId,
                X = x,
                Y = y,
                Radius = radius,
                Color = color,
                Material = material,
                Category = category,
                HandType = handType,
                ShapePoints = shapePoints,
                IsAutoDetected = false,
                IsVirtual = isVirtual,
                Generation = targetGen,
            };
            hold.SetPull(pull);
            hold.SetSqueeze(squeeze);
            hold.HoldProductId = await HoldProducts.HoldProductQueries.CurrentForHoldAsync(db, productId);

            db.Holds.Add(hold);
            await HoldStacker.StackNewAsync(db, [hold]);
            await db.SaveChangesAsync();
            if (!isVirtual && hold.WallPanelId is not null)
            {
                // The 3D model follows in the background: placed from its panel photo, proposals it covers resolved.
                refinementQueue?.Enqueue(wallId, [hold.Id]);
            }

            BlocwerkMetrics.RecordHoldAdded(wallId);
            await _activityLogService.LogAsync(wallId, null, ActivityType.HoldAdded);
            _logger.LogInformation("Hold {HoldId} added to wall {WallId} at generation {Generation} by {UserId}", hold.Id, wallId, targetGen, user.Id);
            return hold;
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    /// <summary>
    /// Resolves the panel stamp for a hold placed while a specific panel was on screen: the panel
    /// row plus the generation that panel's own reads key on. Returns null — meaning "no panel, keep
    /// the wall-level generation", exactly as before — when no panel was given, the panel doesn't
    /// belong to this wall, or a wall update is currently staged. Refuses a panel a newer photo has replaced.
    /// </summary>
    /// <remarks>
    /// Two things this must not get wrong.
    /// Generation: panel reads filter on <c>panel.Generation</c> (WallPanelService.Reads), never on
    /// <c>wall.CurrentGeneration</c> — after a subset promote a panel left untouched stays on an
    /// older generation, so stamping the wall's number would hide the hold from that panel's overlay.
    /// Staging: while <c>wall.StagedAt</c> is set the hold belongs to the staged set at
    /// <c>CurrentGeneration + 1</c>, whose panels don't exist yet under these ids; pinning it to a
    /// live panel would make it disappear at promotion. In that case no stamp is taken and the hold
    /// behaves exactly as it did before (null panel, rendered on the centre panel by the viewer).
    /// </remarks>
    private static async Task<(Guid PanelId, int Generation)?> ResolvePanelStampAsync(
        BlocwerkDbContext db,
        Wall wall,
        Guid? wallPanelId)
    {
        if (wallPanelId is not { } panelId || wall.StagedAt != null)
        {
            return null;
        }

        var panel = await db.WallPanels
            .AsNoTracking()
            .Where(p => p.Id == panelId && p.WallId == wall.Id && p.Photo != null)
            .Select(p => new { p.Id, p.Generation })
            .FirstOrDefaultAsync();
        if (panel is null)
        {
            return null;
        }

        // A panel a newer photo has replaced keeps its Photo, but the wall no longer shows it: a hold stamped onto it
        // would be invisible from the start.
        if (!(await LiveWallHolds.LoadPanelIdsAsync(db, wall.Id)).Contains(panel.Id))
        {
            throw new UserFacingException("This panel photo has been replaced by a newer one. Reload the wall and add the hold there.");
        }

        return (panel.Id, panel.Generation);
    }

    /// <summary>
    /// The wall's live CENTER panel (Col 0, Row 0, latest generation carrying bytes), or null when the
    /// wall has none. This is the panel the viewer already draws a panel-less hold on
    /// (BoulderDetail/BoulderCreate/BoulderRevise all fall back to the center), so stamping it is a
    /// data-only clarification and never moves a hold that renders today.
    /// </summary>
    /// <remarks>
    /// Same staging rule as <see cref="ResolvePanelStampAsync"/>: while <c>wall.StagedAt</c> is set the
    /// hold belongs to the staged set at <c>CurrentGeneration + 1</c>, and pinning it to a live panel
    /// would make it vanish at promotion — so no stamp is taken and the null-panel center fallback
    /// keeps rendering it. <c>Hold.Generation</c> is deliberately NOT touched by this stamp: it keys
    /// cross-generation lineage (<see cref="HoldGenerationLink"/>), the outdated-panel flag and the
    /// change journal, while every read that shows such a hold today resolves it by panel id alone.
    /// </remarks>
    private static async Task<Guid?> ResolveCenterPanelStampAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct)
    {
        var stagedAt = await db.Walls
            .AsNoTracking()
            .Where(w => w.Id == wallId)
            .Select(w => w.StagedAt)
            .FirstOrDefaultAsync(ct);
        if (stagedAt != null)
        {
            return null;
        }

        return await db.WallPanels
            .AsNoTracking()
            .Where(p => p.WallId == wallId && p.Col == 0 && p.Row == 0 && p.Photo != null)
            .OrderByDescending(p => p.Generation)
            .Select(p => (Guid?)p.Id)
            .FirstOrDefaultAsync(ct);
    }

    /// <summary>
    /// Moves the merge survivor onto the panel its new geometry belongs to. The survivor has just
    /// adopted the detected hold's coordinates, and those are panel-LOCAL — kept on another panel they
    /// would be drawn against the wrong image — so it takes the target's panel AND that target's
    /// generation, the pair the panel overlay reads key on together. Only a LIVE target panel is
    /// adopted: inheriting a superseded panel row would drop the survivor out of the live-panel window.
    /// A target with no panel (legacy single-image row) leaves the survivor's own stamp alone, and a
    /// survivor that still has none falls back to the live center panel it already renders on.
    /// </summary>
    private static async Task AdoptMergedPanelStampAsync(
        BlocwerkDbContext db,
        Hold survivor,
        Hold target,
        CancellationToken ct)
    {
        if (target.WallPanelId is { } targetPanelId
            && await db.WallPanels.AnyAsync(p => p.Id == targetPanelId && p.Photo != null, ct))
        {
            survivor.WallPanelId = targetPanelId;
            survivor.Generation = target.Generation;
            return;
        }

        if (survivor.WallPanelId is null)
        {
            survivor.WallPanelId = await ResolveCenterPanelStampAsync(db, survivor.WallId, ct);
        }
    }

    public async Task<Hold> UpdateHoldAsync(Guid holdId, HoldEdit edit)
    {
        using var op = BlocwerkMetrics.TimeOperation("Wall.UpdateHold");
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = user.Id;

            var hold = await db.Holds.FirstOrDefaultAsync(h => h.Id == holdId);
            if (hold == null)
            {
                _logger.LogWarning("Hold {HoldId} not found for update by {UserId}", holdId, user.Id);
                throw new InvalidOperationException("Hold not found");
            }

            await WallAdminGuard.EnsureWallEditorAsync(db, hold.WallId, user.Id, CancellationToken.None);

            var wallStagedAt = await db.Walls.Where(w => w.Id == hold.WallId).Select(w => w.StagedAt).FirstOrDefaultAsync();
            bool isStaging = wallStagedAt != null;

            var (x, y, radius) = edit.KeepGeometry ? (hold.X, hold.Y, hold.Radius) : (edit.X, edit.Y, edit.Radius);
            var before = hold.Clone();
            bool positionChanged = Math.Abs(hold.X - x) > 0.0001 || Math.Abs(hold.Y - y) > 0.0001;

            // Every appearance field is tri-state: absent leaves it alone, present writes it — and a
            // present null CLEARS it. Geometry is the exception, it is always written.
            bool colorChanged = edit.Color.HasValue && hold.Color != edit.Color.Value;
            bool shapeChanged = edit.ShapePoints.HasValue;
            bool nameChanged = edit.Name.HasValue && hold.Name != edit.Name.Value;

            // Stale glyph measurements: a move invalidates the plane position, a real reshape the metric
            // size and pocket holes too (a radius change only counts on a plain circle). Evaluated against
            // the geometry BEFORE it is overwritten below.
            // A smooth outline is stored as the curve through its control points, so that curve is what the
            // reshape test compares.
            var newShape = shapeChanged ? HoldOutlineSpline.Outline(edit.ShapePoints.Value, edit.ShapeControlPoints) : hold.ShapePoints;
            bool reshaped = hold.IsReshape(radius, newShape);
            hold.InvalidateGlyphForEdit(positionChanged, reshaped);

            // An edit in the hold editor is a person looking at this hold: it is there (see Hold.KeptUnconfirmedGeneration).
            hold.KeptUnconfirmedGeneration = null;
            hold.X = x;
            hold.Y = y;
            hold.Radius = radius;
            hold.Color = edit.Color.Or(hold.Color);

            // A person set the colour (also to what was proposed): it is no longer the detection's proposal.
            if (edit.Color.HasValue && !(edit.ColorStillProposed && edit.Color.Value == hold.ProposedColor))
            {
                hold.ProposedColor = null;
            }

            hold.Material = edit.Material.Or(hold.Material);
            hold.HandType = edit.HandType.Or(hold.HandType);
            hold.Category = edit.Category.Or(hold.Category);
            hold.IsOnKickboard = edit.IsOnKickboard.Or(hold.IsOnKickboard);
            if (shapeChanged)
            {
                HoldOutlineSpline.Store(hold, edit.ShapePoints.Value, edit.ShapeControlPoints);
            }

            hold.Name = edit.Name.Or(hold.Name);
            if (edit.Pull.HasValue)
            {
                if (edit.Pull.Value is { } pull && !Hold.IsValidPull(pull))
                {
                    throw new UserFacingException("That pull direction has no direction on the photo. Draw it again.");
                }

                hold.SetPull(edit.Pull.Value);
            }

            if (edit.Squeeze.HasValue)
            {
                if (edit.Squeeze.Value is { } axis && !Hold.IsValidPull(axis))
                {
                    throw new UserFacingException("That squeeze axis has no direction on the photo. Draw it again.");
                }

                hold.SetSqueeze(edit.Squeeze.Value);
            }

            if (edit.Product.HasValue)
            {
                hold.HoldProductId = await HoldProducts.HoldProductQueries.CurrentForHoldAsync(db, edit.Product.Value);
            }

            HoldRevision.EnsureCurrent(db, hold, edit);
            if (edit.StackedOn.HasValue && edit.StackedOn.Value != hold.StackedOnHoldId)
            {
                await HoldStacker.SetBaseAsync(db, hold, edit.StackedOn.Value);
            }

            // Re-place / re-size in the same save: a reshape keeps the facet position, a move gets a new one
            // from the photo's markers or its placed neighbours, so the hold never drops out of 3D.
            var geometryEdited = positionChanged || reshaped;
            if (geometryEdited)
            {
                await HoldGlyphRefresher.TryRefreshAsync(db, [hold], _logger);
            }

            if (positionChanged)
            {
                // Big-wall panel edits pass flagBouldersOnMove:false — between two panel photos taken from
                // slightly different spots, a hold's position drifts by parallax, so a move alone must not
                // flag its boulders. There, "changed" is a manual per-hold decision (Mark modified / Mark
                // unchanged). The single-image editors keep the default, so a move still retires boulders.
                if (edit.FlagBouldersOnMove)
                {
                    var affectedBoulders = await db.BoulderHolds
                        .Where(bh => bh.HoldId == holdId)
                        .Select(bh => bh.Boulder)
                        .Where(b => !b.IsArchived)
                        .ToListAsync();

                    foreach (var boulder in affectedBoulders)
                    {
                        if (isStaging)
                        {
                            boulder.NeedsReview = true;
                        }
                        else if (!boulder.IsHistoric)
                        {
                            boulder.IsHistoric = true;
                        }
                    }
                }

                BlocwerkMetrics.RecordHoldUpdated(hold.WallId, "moved");
                await _activityLogService.LogAsync(hold.WallId, null, ActivityType.HoldMoved);
            }
            else if (nameChanged)
            {
                BlocwerkMetrics.RecordHoldUpdated(hold.WallId, "named");
                await _activityLogService.LogAsync(hold.WallId, null, ActivityType.HoldNamed, hold.Name);
            }
            else if (colorChanged)
            {
                BlocwerkMetrics.RecordHoldUpdated(hold.WallId, "color");
                await _activityLogService.LogAsync(hold.WallId, null, ActivityType.HoldColorChanged);
            }
            else if (shapeChanged)
            {
                BlocwerkMetrics.RecordHoldUpdated(hold.WallId, "shape");
                await _activityLogService.LogAsync(hold.WallId, null, ActivityType.HoldShapeChanged);
            }

            // The hold and every linked twin it changes are saved together in ONE journal batch, so undoing
            // the edit reverts both. The edited hold is the source: its new appearance (colour, material, usage,
            // grip type, kickboard, name) wins verbatim on the twins; geometry stays per panel.
            using (_changeJournal?.BeginBatch("hold-edit", ChangeJournalScopeKind.Wall, hold.WallId))
            {
                await SyncLinkedAppearanceAsync(db, before, hold);
                await HoldRevision.SaveEditAsync(db, holdId, edit);
            }

            if (geometryEdited)
            {
                refinementQueue?.Enqueue(hold.WallId, [hold.Id]);
            }

            _logger.LogInformation("Hold {HoldId} on wall {WallId} updated by {UserId} (moved: {Moved}, renamed: {Renamed}, recolored: {Recolored}, reshaped: {Reshaped})", holdId, hold.WallId, user.Id, positionChanged, nameChanged, colorChanged, shapeChanged);
            return hold;
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    /// <summary>
    /// After a live edit, propagates the edited hold's appearance (Name/Color/Material/Category/HandType)
    /// to every hold transitively linked to it on the same wall — the same physical hold seen on other
    /// panels. The EDITED hold is the source here (its new values win, regardless of centrality). Only
    /// the properties the edit changed, verbatim, on twins of the same generation. No SaveChanges: the caller saves it with the edit.
    /// A blank source name is skipped rather than propagated, so an edit to an unnamed hold can never
    /// blank a named twin. Geometry stays per-panel: ShapePoints/X/Y/Radius describe one photograph.
    /// </summary>
    private static async Task SyncLinkedAppearanceAsync(BlocwerkDbContext db, Hold before, Hold source)
    {
        var links = await db.HoldLinks
            .Where(l => l.WallId == source.WallId)
            .Select(l => new HoldLinkPair(l.HoldAId, l.HoldBId))
            .ToListAsync();
        if (links.Count == 0)
        {
            return;
        }

        var holdIds = links.SelectMany(l => new[] { l.HoldAId, l.HoldBId }).Distinct().ToList();
        if (!holdIds.Contains(source.Id))
        {
            return;
        }

        var component = HoldPropertySync.ConnectedComponents(holdIds, links)
            .FirstOrDefault(c => c.Contains(source.Id));
        if (component is null || component.Count < 2)
        {
            return;
        }

        var twinIds = component.Where(id => id != source.Id).ToList();
        var twins = await db.Holds.Where(h => twinIds.Contains(h.Id) && h.Generation == source.Generation).ToListAsync();
        var pullEdited = before.PullDx != source.PullDx || before.PullDy != source.PullDy
            || before.SqueezeDx != source.SqueezeDx || before.SqueezeDy != source.SqueezeDy;
        var sizes = pullEdited
            ? await LookOver.LookOverFrameSource.SizesAsync(db, [.. twins.Append(source).Select(h => h.WallPanelId).OfType<Guid>().Distinct()], CancellationToken.None)
            : null;
        foreach (var twin in twins)
        {
            HoldPropertySync.CopyChangedAppearance(before, source, twin, sizes);
        }
    }

    /// <summary>
    /// Flags <paramref name="hold"/> and every overlap twin of it on a MORE peripheral panel as needing
    /// review, and returns the ids it flagged (the hold plus those twins) so the caller can scope the
    /// boulder fan-out to the same set. Reuses <see cref="GetPeripheralTwinIdsAsync"/> — the one traversal
    /// the unchanged-verdict path already uses — so both verdicts propagate over identical edges. No
    /// SaveChanges: the caller commits. A "changed" hold is physically a different hold, so every flagged
    /// copy also loses its glyph measurements and fingerprint (<see cref="Hold.InvalidateGlyphMeasurements"/>).
    /// </summary>
    private async Task<HashSet<Guid>> FlagHoldAndPeripheralTwinsAsync(BlocwerkDbContext db, Hold hold)
    {
        // "Changed" says a hold is there (another one than before): the clicked hold is confirmed by that.
        hold.KeptUnconfirmedGeneration = null;
        hold.NeedsReview = true;
        hold.InvalidateGlyphMeasurements();
        hold.ForgetMountedHold();

        var peripheralTwinIds = await GetPeripheralTwinIdsAsync(db, hold);
        var flagged = new HashSet<Guid>(peripheralTwinIds) { hold.Id };
        if (peripheralTwinIds.Count == 0)
        {
            return flagged;
        }

        var twins = await db.Holds
            .Where(h => peripheralTwinIds.Contains(h.Id))
            .ToListAsync();
        foreach (var twin in twins)
        {
            twin.NeedsReview = true;
            twin.InvalidateGlyphMeasurements();
            twin.ForgetMountedHold();
        }

        return flagged;
    }

    /// <summary>
    /// Overlap twins of <paramref name="hold"/> (linked via <see cref="HoldLink"/>) that sit on a MORE
    /// peripheral panel — further from the (0,0) centre. The centre panel is ground truth, so a verdict
    /// recorded here — unchanged OR changed — carries to those twins (the same physical hold on an outer
    /// photo). Shared by both directions so neither can drift from the other.
    /// </summary>
    private async Task<List<Guid>> GetPeripheralTwinIdsAsync(BlocwerkDbContext db, Hold hold)
    {
        var twinIds = await db.HoldLinks
            .Where(l => l.HoldAId == hold.Id || l.HoldBId == hold.Id)
            .Select(l => l.HoldAId == hold.Id ? l.HoldBId : l.HoldAId)
            .ToListAsync();
        if (twinIds.Count == 0)
        {
            return [];
        }

        var selfCentrality = await PanelCentralityAsync(db, hold.WallPanelId);
        var twins = await db.Holds
            .Where(h => twinIds.Contains(h.Id))
            .Select(h => new { h.Id, h.WallPanelId })
            .ToListAsync();

        var peripheral = new List<Guid>();
        foreach (var twin in twins)
        {
            if (await PanelCentralityAsync(db, twin.WallPanelId) > selfCentrality)
            {
                peripheral.Add(twin.Id);
            }
        }

        return peripheral;
    }

    // A panel's distance from the (0,0) centre on the sparse panel grid (Manhattan). A null panel is a
    // legacy single-photo/centre hold, treated as the centre (0). Smaller = more central = more authoritative.
    private static async Task<int> PanelCentralityAsync(BlocwerkDbContext db, Guid? panelId)
    {
        if (panelId is not { } id)
        {
            return 0;
        }

        var pos = await db.WallPanels
            .Where(p => p.Id == id)
            .Select(p => new { p.Col, p.Row })
            .FirstOrDefaultAsync();
        return pos is null ? 0 : Math.Abs(pos.Col) + Math.Abs(pos.Row);
    }

    public async Task DeleteHoldAsync(Guid holdId)
    {
        await DeleteHoldRetiringAsync(holdId);
    }

    public async Task<IReadOnlyList<RetiredBoulder>> DeleteHoldRetiringAsync(Guid holdId)
    {
        using var op = BlocwerkMetrics.TimeOperation("Wall.DeleteHold");
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = user.Id;

            var hold = await db.Holds.FirstOrDefaultAsync(h => h.Id == holdId);
            if (hold == null)
            {
                _logger.LogWarning("Hold {HoldId} not found for delete by {UserId}", holdId, user.Id);
                throw new InvalidOperationException("Hold not found");
            }

            await WallAdminGuard.EnsureWallEditorAsync(db, hold.WallId, user.Id, CancellationToken.None);

            // Everything that references the hold with a Restrict FK — boulder memberships (each
            // active boulder is flagged historic), panel links, and the cross-generation lineage
            // rows, which are tombstoned rather than destroyed.
            var retired = new List<Boulder>();
            var historicCount = await HoldDeletion.PrepareHoldForDeleteAsync(db, holdId, retired: retired);

            db.Holds.Remove(hold);

            // A named batch, so the delete is findable in the journal for a later revert instead of
            // landing in an anonymous adhoc batch.
            using (_changeJournal?.BeginBatch("hold-delete", ChangeJournalScopeKind.Wall, hold.WallId))
            {
                await db.SaveChangesAsync();
            }

            BlocwerkMetrics.RecordHoldDeleted(hold.WallId);
            await _activityLogService.LogAsync(hold.WallId, null, ActivityType.HoldDeleted);
            _logger.LogInformation("Hold {HoldId} on wall {WallId} deleted by {UserId}, {HistoricCount} boulder(s) made historic", holdId, hold.WallId, user.Id, historicCount);
            return retired.Select(b => new RetiredBoulder(b.Id, b.Name)).ToList();
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    public async Task ClearAutoDetectedHoldsAsync(Guid wallId)
    {
        using var op = BlocwerkMetrics.TimeOperation("Wall.ClearAutoDetectedHolds", wallId);
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = user.Id;
            await WallAdminGuard.EnsureWallEditorAsync(db, wallId, user.Id, CancellationToken.None);

            var wall = await db.Walls.FirstOrDefaultAsync(w => w.Id == wallId);
            if (wall == null)
            {
                _logger.LogWarning("Wall {WallId} not found for clearing auto-detected holds by {UserId}", wallId, user.Id);
                throw new InvalidOperationException("Wall not found");
            }

            var autoHolds = await db.Holds
                .Where(h => h.WallId == wallId && h.IsAutoDetected && h.Generation == wall.CurrentGeneration)
                .ToListAsync();

            // Memberships are LEFT ALONE deliberately. This is an unfiltered bulk delete of every
            // auto-detected hold at the current generation, and auto-detected holds are exactly what
            // users build boulders from — detaching them here would silently retire live boulders for
            // a clean-up action. The Restrict FK on BoulderHold must keep failing loudly instead, so
            // the user finds out rather than losing boulders to a log line nobody reads.
            await HoldDeletion.PrepareHoldsForDeleteAsync(
                db, autoHolds.Select(h => h.Id).ToList(), HoldDeleteBoulderPolicy.LeaveUntouched);
            db.Holds.RemoveRange(autoHolds);

            // A named batch, so this bulk delete is findable in the journal for a later revert.
            using (FeedScope.Begin(wallId, "hold-clear-autodetected"))
            using (_changeJournal?.BeginBatch("hold-clear-autodetected", ChangeJournalScopeKind.Wall, wallId))
            {
                await db.SaveChangesAsync();
            }

            _logger.LogInformation("Wall {WallId} auto-detected holds cleared by {UserId}: {RemovedCount} removed", wallId, user.Id, autoHolds.Count);
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    public async Task SetBorderPointsAsync(Guid wallId, List<ShapePoint> points)
    {
        using var op = BlocwerkMetrics.TimeOperation("Wall.SetBorderPoints", wallId);
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = user.Id;
            await WallAdminGuard.EnsureWallAdminAsync(db, wallId, user.Id, CancellationToken.None);

            var wall = await db.Walls.FirstOrDefaultAsync(w => w.Id == wallId);
            if (wall == null)
            {
                _logger.LogWarning("Wall {WallId} not found for setting border points by {UserId}", wallId, user.Id);
                throw new InvalidOperationException("Wall not found");
            }

            wall.BorderPoints = points;
            await db.SaveChangesAsync();
            _logger.LogInformation("Wall {WallId} border points set by {UserId}: {PointCount} point(s)", wallId, user.Id, points.Count);
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    /// <summary>
    /// Builds the "this hold is still on the wall" test for <see cref="CleanOutsideBorderAsync"/>.
    /// Segments describe the wall in full when there are any, so a hold survives if it sits in any one
    /// of them; only a segment-less wall falls back to the border polygon. Returns <c>null</c> when the
    /// wall has neither — nothing may be deleted on a wall whose shape is unknown.
    /// </summary>
    private static Func<Hold, bool>? BuildInsideWallPredicate(Wall wall)
    {
        var segments = wall.Segments.ToList();
        if (segments.Count > 0)
        {
            return h => WallProjection.IsInsideAnySegment(h.X, h.Y, segments);
        }

        if (wall.BorderPoints == null || wall.BorderPoints.Count < 3)
        {
            return null;
        }

        var borderPolygon = wall.BorderPoints.Select(p => (p.Dx, p.Dy)).ToList();
        return h => IsPointInPolygon(h.X, h.Y, borderPolygon);
    }

    public async Task<int> CleanOutsideBorderAsync(Guid wallId)
    {
        using var op = BlocwerkMetrics.TimeOperation("Wall.CleanOutsideBorder", wallId);
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = user.Id;
            await WallAdminGuard.EnsureWallAdminAsync(db, wallId, user.Id, CancellationToken.None);

            var wall = await db.Walls
                           .Include(w => w.Holds)
                           .Include(w => w.Segments)
                           .FirstOrDefaultAsync(w => w.Id == wallId);
            if (wall == null)
            {
                _logger.LogWarning("Wall {WallId} not found for clean outside border by {UserId}", wallId, user.Id);
                throw new InvalidOperationException("Wall not found");
            }

            if (BuildInsideWallPredicate(wall) is not { } isInside)
            {
                return 0;
            }

            var toRemove = wall.Holds
                .Where(h => h.Generation == wall.CurrentGeneration && !isInside(h))
                .ToList();

            // Memberships are LEFT ALONE deliberately, as in ClearAutoDetectedHoldsAsync: this deletes
            // every current-generation hold outside the border with no boulder filter at all, so
            // detaching would retire live boulders for a geometry clean-up. The loud Restrict FK
            // failure is the intended outcome — the user must move the border or the hold instead.
            await HoldDeletion.PrepareHoldsForDeleteAsync(
                db, toRemove.Select(h => h.Id).ToList(), HoldDeleteBoulderPolicy.LeaveUntouched);
            db.Holds.RemoveRange(toRemove);

            // A named batch, so this bulk delete is findable in the journal for a later revert.
            using (FeedScope.Begin(wallId, "hold-clean-outside-border"))
            using (_changeJournal?.BeginBatch("hold-clean-outside-border", ChangeJournalScopeKind.Wall, wallId))
            {
                await db.SaveChangesAsync();
            }

            _logger.LogInformation("Wall {WallId} cleaned outside border by {UserId}: {RemovedCount} hold(s) removed", wallId, user.Id, toRemove.Count);
            return toRemove.Count;
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    public async Task<List<WallMember>> GetMembersAsync(Guid wallId)
    {
        using var op = BlocwerkMetrics.TimeOperation("Wall.GetMembers", wallId);
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = user.Id;

            // WallMember carries no query filter of its own, so the wall id alone used to hand ANY signed-in
            // caller any wall's member list. Reaching through to db.Walls puts it under the membership filter (and the
            // kiosk wall gate); anyone else gets an empty list.
            return await db.WithoutHidden(db.WallMembers)
                .AsNoTracking()
                .Include(wm => wm.User)
                .Where(wm => wm.WallId == wallId && db.Walls.Any(w => w.Id == wallId))
                .OrderBy(wm => wm.JoinedAt)
                .ToListAsync();
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    public async Task<bool> IsMemberAsync(Guid wallId)
    {
        using var op = BlocwerkMetrics.TimeOperation("Wall.IsMember", wallId);
        try
        {
            User user;
            try
            {
                user = await _currentUserService.GetCurrentUserAsync();
            }
            catch (UnauthorizedAccessException)
            {
                return false;
            }

            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = user.Id;
            return await db.Walls.AnyAsync(w => w.Id == wallId)
                   && !await Access.GuestAccess.IsGuestAsync(db, wallId, user.Id);
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    public async Task<bool> UsersShareAWallAsync(Guid userA, Guid userB)
    {
        using var op = BlocwerkMetrics.TimeOperation("Wall.UsersShareAWall");
        try
        {
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = Guid.Empty;

            // userA is the one looking: a hidden userB shares a wall with nobody but themselves.
            if (userA != userB && db.IsListedAsHidden(userB))
            {
                return false;
            }

            var wallsOfA = db.WallMembers.Where(m => m.UserId == userA).Select(m => m.WallId);
            return await db.WallMembers.AnyAsync(m => m.UserId == userB && wallsOfA.Contains(m.WallId))
                || await GymWallAccess.ShareAWallAsync(db, userA, userB);
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    public async Task SetMemberRoleAsync(Guid wallId, Guid userId, WallRole role)
    {
        using var op = BlocwerkMetrics.TimeOperation("Wall.SetMemberRole", wallId);
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = user.Id;

            var wall = await db.Walls
                           .Include(w => w.Members)
                           .FirstOrDefaultAsync(w => w.Id == wallId);
            if (wall == null)
            {
                _logger.LogWarning("Wall {WallId} not found for member role change by {UserId}", wallId, user.Id);
                throw new InvalidOperationException("Wall not found");
            }

            // Owner-aware admin check: a bare-owner (no explicit Admin member row) counts as admin,
            // matching the client _isAdmin gate. Everyone else is rejected exactly as before.
            await WallAdminGuard.EnsureWallAdminAsync(db, wallId, user.Id, CancellationToken.None);

            // The owner is the wall's admin by ownership; a role row of theirs must never demote them.
            if (userId == wall.OwnerId)
            {
                throw new InvalidOperationException(OwnerRoleMessage);
            }

            // Nor may an admin take their own admin role away: only another admin could give it back.
            if (userId == user.Id && role != WallRole.Admin)
            {
                throw new InvalidOperationException(SelfRoleMessage);
            }

            var membership = await db.WallMembers
                .FirstOrDefaultAsync(wm => wm.WallId == wallId && wm.UserId == userId);
            if (membership == null)
            {
                _logger.LogWarning("Member {TargetUserId} not found on wall {WallId} for role change by {UserId}", userId, wallId, user.Id);
                throw new InvalidOperationException("Member not found");
            }

            var becomesGuest = role == WallRole.Guest && membership.Role != WallRole.Guest;
            membership.Role = role;
            if (becomesGuest)
            {
                await Access.GuestDemotion.ApplyAsync(db, wall, membership);
            }

            await db.SaveChangesAsync();

            await _activityLogService.LogAsync(wallId, null, ActivityType.MemberRoleChanged, $"Role changed to {role}");
            _logger.LogInformation("Member {TargetUserId} on wall {WallId} role changed to {Role} by {UserId}", userId, wallId, role, user.Id);
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    /// <inheritdoc/>
    public async Task SetMaintenanceAsync(Guid wallId, bool underMaintenance)
    {
        using var op = BlocwerkMetrics.TimeOperation("Wall.SetMaintenance", wallId);
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = user.Id;

            // Owner or an Admin member may toggle update mode. Loading is filter-ignoring so an owner
            // without an explicit member row can still administer their own wall.
            await WallAdminGuard.EnsureWallAdminAsync(db, wallId, user.Id, CancellationToken.None);

            var wall = await db.Walls
                .IgnoreQueryFilters()
                .FirstOrDefaultAsync(w => w.Id == wallId);
            if (wall == null)
            {
                throw new InvalidOperationException("Wall not found");
            }

            wall.UnderMaintenance = underMaintenance;
            wall.MaintenanceByUserId = underMaintenance ? user.Id : null;
            await db.SaveChangesAsync();

            _logger.LogInformation(
                "Wall {WallId} update mode set to {State} by {UserId}", wallId, underMaintenance, user.Id);
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    public async Task SetAnonymousKioskSettingAsync(Guid wallId, bool allowed)
    {
        using var op = BlocwerkMetrics.TimeOperation("Wall.SetAnonymousKioskSetting", wallId);
        try
        {
            // A kiosk session must not be able to grant its own tablet an unauthenticated write.
            // The service guard is the real gate; the card is also hidden on a tablet.
            KioskGuard.EnsureNotKiosk(_kioskContext, "Changing kiosk setting permission");

            var user = await _currentUserService.GetCurrentUserAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = user.Id;

            // Owner or an Admin member, exactly as update mode. Filter-ignoring so an owner without
            // an explicit member row can still administer their own wall.
            await WallAdminGuard.EnsureWallAdminAsync(db, wallId, user.Id, CancellationToken.None);

            var wall = await db.Walls
                .IgnoreQueryFilters()
                .FirstOrDefaultAsync(w => w.Id == wallId);
            if (wall == null)
            {
                throw new InvalidOperationException("Wall not found");
            }

            wall.AllowAnonymousKioskSetting = allowed;
            await db.SaveChangesAsync();

            _logger.LogInformation(
                "Wall {WallId} anonymous kiosk setting set to {State} by {UserId}", wallId, allowed, user.Id);
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    public async Task SetKioskKeyboardShortcutsAsync(Guid wallId, bool allowed)
    {
        using var op = BlocwerkMetrics.TimeOperation("Wall.SetKioskKeyboardShortcuts", wallId);
        try
        {
            // A kiosk session must not be able to grant its own tablet keyboard shortcuts.
            // The service guard is the real gate; the card is also hidden on a tablet.
            KioskGuard.EnsureNotKiosk(_kioskContext, "Changing kiosk keyboard shortcut permission");

            var user = await _currentUserService.GetCurrentUserAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = user.Id;

            // Owner or an Admin member, exactly as update mode. Filter-ignoring so an owner without
            // an explicit member row can still administer their own wall.
            await WallAdminGuard.EnsureWallAdminAsync(db, wallId, user.Id, CancellationToken.None);

            var wall = await db.Walls
                .IgnoreQueryFilters()
                .FirstOrDefaultAsync(w => w.Id == wallId);
            if (wall == null)
            {
                throw new InvalidOperationException("Wall not found");
            }

            wall.AllowKioskKeyboardShortcuts = allowed;
            await db.SaveChangesAsync();

            _logger.LogInformation(
                "Wall {WallId} kiosk keyboard shortcuts set to {State} by {UserId}", wallId, allowed, user.Id);
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    private static bool IsPointInPolygon(double px, double py, List<(double X, double Y)> polygon) =>
        WallProjection.IsPointInPolygon(px, py, polygon);

    /// <summary>
    /// The ids of the panels currently LIVE — the latest-generation panel that still has a Photo at
    /// each (Col,Row) position. Mirrors <c>WallPanelService.GetPanelsAsync</c>'s dedup so a wall-level
    /// hold read shows exactly the holds on the panels the grid renders: after a subset promote this
    /// spans generations (an updated position at the new generation, an untouched one at its old
    /// generation) and never the superseded panel rows a re-shoot leaves behind.
    /// </summary>
    private static Task<List<Guid>> LoadLivePanelIdsAsync(BlocwerkDbContext db, Guid wallId) =>
        LiveWallHolds.LoadPanelIdsAsync(db, wallId);
}
