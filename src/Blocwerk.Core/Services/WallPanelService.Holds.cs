using Blocwerk.Core.Data;
using Blocwerk.Core.Detection.Outlines;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Feed;
using Blocwerk.Core.HoldLinks;
using Blocwerk.Core.HoldStacks;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services;

/// <summary>
/// User-placed hold edits made during big-wall overlap confirmation, for holds the matcher
/// missed. Mutations are gated by <see cref="WallAdminGuard"/>.
/// </summary>
public partial class WallPanelService
{
    /// <inheritdoc/>
    public async Task<Guid> AddPanelHoldAsync(
        Guid wallId,
        Guid panelId,
        double x,
        double y,
        double radius,
        string? color = null,
        HoldCategory? category = null,
        List<ShapePoint>? shapePoints = null,
        HoldMaterial? material = null,
        HoldHandType? handType = null,
        ShapePoint? pull = null,
        Guid? productId = null,
        ShapePoint? squeeze = null,
        List<ShapePoint>? shapeControlPoints = null,
        string? name = null,
        bool isOnKickboard = false,
        Guid? stackedOnHoldId = null,
        HoldProducts.HoldSetPlace place = default)
    {
        HoldNameTooLongException.ThrowIfTooLong(name);
        var user = await currentUserService.GetCurrentUserAsync();
        await using var db = await dbContextFactory.CreateDbContextAsync();
        db.CurrentUserId = user.Id;
        // Per-panel hold add is hold-editing, reached by the normal per-panel editor on multi-image
        // walls, so moderators may use it. Admins/owners still pass. The admin-only big-wall staging
        // session is separately gated at the WallBigUpdateService level.
        await WallAdminGuard.EnsureWallEditorAsync(db, wallId, user.Id, CancellationToken.None);

        var wall = await db.Walls.FirstOrDefaultAsync(w => w.Id == wallId);
        if (wall is null)
        {
            throw new InvalidOperationException("Wall not found");
        }

        var panel = await db.WallPanels.FirstOrDefaultAsync(p => p.Id == panelId && p.WallId == wallId);
        if (panel is null)
        {
            throw new InvalidOperationException("Panel not found");
        }

        // A STAGED panel gets a STAGED hold. The neighbour-overlap step's "moved → add the missing hold"
        // action runs against the in-flight update's staged panels and lands here; stamping the LIVE
        // generation there produced a hold that promote then saw as an old gen-N hold on an updated panel,
        // gave a successor clone and a lineage link to — a phantom duplicate of a hold the user had just
        // placed. Matching AddStagedHoldAsync's generation is the whole fix: the row is then promoted in
        // place with the rest of the panel's staged detections, exactly once.
        var stagedPanel = panel.StagedPhoto is not null && panel.Generation == wall.CurrentGeneration + 1;

        // An older photo keeps the holds it had.
        if (panel.Photo is not null && !(await LiveWallHolds.LoadPanelIdsAsync(db, wallId)).Contains(panelId))
        {
            throw new UserFacingException(LiveWallHolds.PanelReplaced);
        }

        // The panel's generation, never the wall's: a panel the last update left out is older than the wall, and its
        // holds are read by its own.
        var generation = panel.Generation;

        var hold = new Hold
        {
            WallId = wallId,
            WallPanelId = panelId,
            X = Math.Clamp(x, 0, 1),
            Y = Math.Clamp(y, 0, 1),
            Radius = Math.Clamp(radius, 0.003, 0.2),
            Color = color,
            Name = name,
            IsOnKickboard = isOnKickboard,
            Material = material,
            HandType = handType,
            Generation = generation,
            IsAutoDetected = false,
            NeedsReview = true,
        };
        HoldOutlineSpline.Store(hold, shapePoints, shapeControlPoints);
        hold.SetPull(pull);
        hold.SetSqueeze(squeeze);
        hold.HoldProductId = await HoldProducts.HoldProductQueries.CurrentForHoldAsync(db, productId);
        await HoldProducts.HoldPlaceInProduct.WriteAsync(
            db, hold, false, FieldUpdate<Guid?>.Set(place.SetMemberId), FieldUpdate<HoldMounts?>.Set(place.Mount));
        if (category is not null)
        {
            hold.Category = category.Value;
        }

        // A chosen base first: the rule below leaves it, and puts nothing the hold sits on onto the hold itself.
        await HoldStacker.SetBaseAsync(db, hold, stackedOnHoldId);
        db.Holds.Add(hold);
        await HoldStacker.StackNewAsync(db, [hold]);

        // A hold on a staged panel is the editors' until the update is promoted, as for AddStagedHoldAsync.
        using (stagedPanel ? FeedAudienceScope.Begin(FeedAudience.Setters) : null)
        {
            await db.SaveChangesAsync();
        }

        if (!stagedPanel)
        {
            // The 3D model follows in the background, as for holds added through WallService.
            refinementQueue?.Enqueue(wallId, [hold.Id]);
        }

        logger.LogInformation(
            "Hold {HoldId} manually added to panel {PanelId} on wall {WallId} (gen {Gen}, staged {Staged}) by {UserId}",
            hold.Id, panelId, wallId, generation, stagedPanel, user.Id);
        return hold.Id;
    }

    /// <summary>The refusal of a hold linked to itself.</summary>
    public const string LinkSelfMessage = "A hold cannot be linked to itself.";

    /// <summary>The refusal of a link naming a hold that is not on the wall.</summary>
    public const string LinkHoldMissingMessage = "Both holds must exist on this wall.";

    /// <summary>The refusal of a link between two holds of one panel (or holds without a panel).</summary>
    public const string LinkSamePanelMessage = "Linked holds must sit on two different panels.";

    /// <summary>The refusal of a link that would give a hold a second link to the other one's panel.</summary>
    public const string LinkClashMessage =
        "One of these holds is already linked to another hold on the other photo. Break that link first.";

    /// <summary>Gets or sets what runs between the link check and the write (tests: two links made at once).</summary>
    internal Func<Task>? AfterLinkCheck { get; set; }

    /// <inheritdoc/>
    public async Task CreateHoldLinkAsync(Guid wallId, Guid holdAId, Guid holdBId)
    {
        if (holdAId == holdBId)
        {
            throw new UserFacingException(LinkSelfMessage);
        }

        var user = await currentUserService.GetCurrentUserAsync();
        await using var db = await dbContextFactory.CreateDbContextAsync();
        db.CurrentUserId = user.Id;
        await WallAdminGuard.EnsureWallEditorAsync(db, wallId, user.Id, CancellationToken.None);

        // One writer of the wall's links at a time: two links made at once must not both pass the check below.
        using var holdWrite = await WallHoldWriteLock.AcquireAsync(wallId);

        // Both holds must exist on this wall — and, to be a cross-panel seam link, sit on two
        // different panels. One query, then validate before touching anything.
        var holds = await db.Holds
            .Where(h => (h.Id == holdAId || h.Id == holdBId) && h.WallId == wallId)
            .Select(h => new { h.Id, h.WallPanelId })
            .ToListAsync();
        if (holds.Count != 2)
        {
            throw new UserFacingException(LinkHoldMissingMessage);
        }

        if (holds[0].WallPanelId is null
            || holds[1].WallPanelId is null
            || holds[0].WallPanelId == holds[1].WallPanelId)
        {
            throw new UserFacingException(LinkSamePanelMessage);
        }

        if (!await IsNewLinkAsync(db, wallId, holdAId, holdBId))
        {
            return;
        }

        if (AfterLinkCheck is { } afterCheck)
        {
            await afterCheck();
        }

        db.HoldLinks.Add(new HoldLink
        {
            WallId = wallId,
            HoldAId = holdAId,
            HoldBId = holdBId,
            Kind = HoldLinkKind.Same,
            CreatedByUserId = user.Id,
        });
        await db.SaveChangesAsync();

        // Best-effort: the link itself is committed above; a failure copying appearance must not surface
        // link creation as failed — the startup backfill reconciles it.
        try
        {
            // A new link is rule 2: defaults fill from the twin; explicit disagreements go to the wall's winner panel.
            var report = await LinkedHoldSync.ReconcileAsync(db, wallId, holdAId);
            if (report.Any)
            {
                await db.SaveChangesAsync();
            }
        }
        catch (Exception copyEx)
        {
            logger.LogWarning(copyEx, "Failed to copy appearance across new hold link {HoldA} <-> {HoldB}; the backfill will reconcile it.", holdAId, holdBId);
        }

        logger.LogInformation(
            "Hold link {HoldA} <-> {HoldB} created on wall {WallId} by {UserId}",
            holdAId, holdBId, wallId, user.Id);
    }

    /// <summary>
    /// False when the pair is linked already (re-linking is a no-op, as in ConfirmPanelAsync); refuses a link that
    /// would give either hold a second link to the other one's panel (<see cref="HoldLinkClash"/>).
    /// </summary>
    private static async Task<bool> IsNewLinkAsync(BlocwerkDbContext db, Guid wallId, Guid holdAId, Guid holdBId)
    {
        var existing = (await db.HoldLinks
                .Where(l => l.WallId == wallId)
                .Select(l => new { l.HoldAId, l.HoldBId })
                .ToListAsync())
            .Select(e => (A: e.HoldAId, B: e.HoldBId))
            .ToList();
        var key = Unordered(holdAId, holdBId);
        if (existing.Any(e => Unordered(e.A, e.B) == key))
        {
            return false;
        }

        var panelOf = await HoldLinkClash.PanelsAsync(db, existing.SelectMany(e => new[] { e.A, e.B }).Append(holdAId).Append(holdBId));
        if (HoldLinkClash.Find(existing, panelOf, holdAId, holdBId) is not null)
        {
            throw new UserFacingException(LinkClashMessage);
        }

        return true;
    }

    /// <summary>
    /// Re-opens the cross-panel linking callout for a wall whose links just stopped being trustworthy
    /// within the current generation. No SaveChanges — the caller commits it with its own work.
    /// </summary>
    private static async Task ClearLinksFinalizedAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct)
    {
        var wall = await db.Walls.IgnoreQueryFilters().FirstOrDefaultAsync(w => w.Id == wallId, ct);
        if (wall is not null)
        {
            wall.LinksFinalizedGeneration = null;
        }
    }

    /// <inheritdoc/>
    public async Task SetHoldLinksFinalizedAsync(Guid wallId, bool finalized, CancellationToken ct = default)
    {
        // A kiosk tablet must never be able to silence an editor-facing prompt on the wall it is
        // bolted to; the same rule the other per-wall settings follow.
        KioskGuard.EnsureNotKiosk(kioskContext, "Finalizing cross-panel hold links");

        var user = await currentUserService.GetCurrentUserAsync();
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        db.CurrentUserId = user.Id;

        // Editor, matching exactly who is shown the callout this hides.
        await WallAdminGuard.EnsureWallEditorAsync(db, wallId, user.Id, ct);

        // Filter-ignoring so an owner without an explicit member row can still settle their own wall.
        var wall = await db.Walls
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(w => w.Id == wallId, ct);
        if (wall is null)
        {
            throw new InvalidOperationException("Wall not found");
        }

        wall.LinksFinalizedGeneration = finalized ? wall.CurrentGeneration : null;
        await db.SaveChangesAsync(ct);

        logger.LogInformation(
            "Cross-panel hold links on wall {WallId} marked {State} at generation {Generation} by {UserId}",
            wallId, finalized ? "finalized" : "unfinalized", wall.CurrentGeneration, user.Id);
    }

    /// <inheritdoc/>
    public async Task DeleteHoldLinkAsync(Guid wallId, Guid holdAId, Guid holdBId)
    {
        var user = await currentUserService.GetCurrentUserAsync();
        await using var db = await dbContextFactory.CreateDbContextAsync();
        db.CurrentUserId = user.Id;
        await WallAdminGuard.EnsureWallEditorAsync(db, wallId, user.Id, CancellationToken.None);

        // Match the unordered pair within this wall; a no-op when absent keeps breaking idempotent.
        var links = await db.HoldLinks
            .Where(l => l.WallId == wallId
                && ((l.HoldAId == holdAId && l.HoldBId == holdBId)
                    || (l.HoldAId == holdBId && l.HoldBId == holdAId)))
            .ToListAsync();
        if (links.Count == 0)
        {
            return;
        }

        db.HoldLinks.RemoveRange(links);
        await db.SaveChangesAsync();

        logger.LogInformation(
            "Hold link {HoldA} <-> {HoldB} removed on wall {WallId} by {UserId}",
            holdAId, holdBId, wallId, user.Id);
    }
}
