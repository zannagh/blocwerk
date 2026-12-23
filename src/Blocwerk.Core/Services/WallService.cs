using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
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
}
