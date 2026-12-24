using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Public;
using Blocwerk.Core.Telemetry;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services;

public partial class BoulderService : IBoulderService
{
    /// <summary>
    /// Thrown by <see cref="ReviseBoulderAsync"/> when another climber has already sent the boulder
    /// so only its name and grade may change. Exposed as a const so the offline controller can list
    /// it among its permanent (non-retryable) rejections without the two strings drifting apart.
    /// </summary>
    public const string SentByOthersRevisionMessage =
        "This boulder has already been sent by others; only its name and grade can be changed";

    /// <summary>
    /// Thrown by <see cref="CreateBoulderAsync"/> when the client-minted id is the caller's own boulder on another wall:
    /// not a replay of this create. A permanent refusal for the offline queue and the companion app.
    /// </summary>
    public const string IdOnOtherWallMessage = "This boulder id is already used on another wall.";

    /// <summary>
    /// Thrown by <see cref="AcceptGradeProposalAsync"/> when the open proposal's grade is no longer the one the caller saw
    /// (a second propose updated it in place).
    /// </summary>
    public const string ProposalChangedMessage = "The grade proposal changed meanwhile. Look at it again before accepting.";

    /// <summary>
    /// Thrown by <see cref="ReviseBoulderAsync"/> when the acting user is neither the boulder's
    /// creator, one of its setters, nor a wall admin. Exposed as a const so the offline controller
    /// can list it among its permanent (non-retryable) rejections without the strings drifting apart.
    /// </summary>
    public const string CreatorOrAdminRevisionMessage =
        "Only the creator, a setter, or a wall admin can revise a boulder";

    private readonly IDbContextFactory<BlocwerkDbContext> _dbContextFactory;

    private readonly ICurrentUserService _currentUserService;

    private readonly IActivityLogService _activityLogService;

    private readonly ILogger<BoulderService> _logger;

    private readonly IKioskContext? _kioskContext;

    private readonly IKioskKeyValidator? _kioskKeyValidator;

    private readonly KioskAnonymousSettingThrottle? _kioskThrottle;

    private readonly IPushNotificationService? _pushNotificationService;

    private readonly IBetaVideoStorage? clipStorage;

    /// <summary>Creates the service.</summary>
    /// <remarks>
    /// <c>kioskContext</c> is optional, like <c>WallService</c>'s: hosts without an HTTP layer
    /// (tests, tooling) never register one, which simply means "never a kiosk". It LOOSENS reads for
    /// an anonymous kiosk browsing its own wall, and — only together with the two collaborators
    /// below — the ONE anonymous write in the app: setting a boulder at an unattended tablet.
    /// <para>
    /// <c>kioskKeyValidator</c> and <c>kioskThrottle</c> are optional for the same hosting reason and
    /// fail CLOSED: without the validator a kiosk key cannot be re-checked against the database, and
    /// without the throttle an unattended write surface would be unbounded, so either one missing
    /// means no anonymous create at all. Nothing about the ORDINARY signed-in path changes when they
    /// are absent.
    /// </para>
    /// </remarks>
    public BoulderService(
        IDbContextFactory<BlocwerkDbContext> dbContextFactory,
        ICurrentUserService currentUserService,
        IActivityLogService activityLogService,
        ILogger<BoulderService> logger,
        IKioskContext? kioskContext = null,
        IKioskKeyValidator? kioskKeyValidator = null,
        KioskAnonymousSettingThrottle? kioskThrottle = null,
        IPushNotificationService? pushNotificationService = null,
        IBetaVideoStorage? clipStorage = null)
    {
        this.clipStorage = clipStorage;
        _dbContextFactory = dbContextFactory;
        _currentUserService = currentUserService;
        _activityLogService = activityLogService;
        _logger = logger;
        _kioskContext = kioskContext;
        _kioskKeyValidator = kioskKeyValidator;
        _kioskThrottle = kioskThrottle;
        _pushNotificationService = pushNotificationService;
    }

    private async Task<Guid> ResolveViewerIdAsync()
    {
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            return user.Id;
        }
        catch (UnauthorizedAccessException) when (KioskViewing.ViewableWallId(_kioskContext) is not null)
        {
            return Guid.Empty;
        }
    }

    // Whoever came by a link reads "a setter" on a public wall for everybody who does not share, and no climb of anybody.
    private async Task MaskSettersAsync(BlocwerkDbContext db, Boulder? boulder, bool shareLink)
    {
        if (boulder is not null && await PublicWallSetters.ApplyAsync(db, boulder.WallId, _kioskContext, shareLink, _currentUserService))
        {
            await PublicWallSetters.MaskAsync(db, boulder.WallId, [boulder]);
            boulder.Attempts = [];
        }
    }

    public async Task<Boulder?> GetBoulderAsync(Guid boulderId)
    {
        using var op = BlocwerkMetrics.TimeOperation("Boulder.Get");
        try
        {
            // Browsing boulders is the whole job of a wall-mounted tablet, and it does that with
            // nobody picked for most of the day. An anonymous kiosk therefore reads like a
            // share-token viewer — Guid.Empty opens the membership half of the wall filter — while
            // the reach-through to db.Walls below keeps it inside the kiosk's OWN wall, because
            // every context is stamped with that wall id. Any other anonymous caller still throws.
            var viewerId = await ResolveViewerIdAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = viewerId;

            var boulder = await db.Boulders

                // Attempts are unbounded and nobody reads boulder.Attempts off this call — the
                // detail page loads them separately (with the User) only when shown — so don't drag
                // them in here. Two collection includes remain (BoulderHolds + Setters), so split the
                // query to avoid a cartesian blow-up. AsNoTracking: read-only display.
                .AsSplitQuery()
                .AsNoTracking()
                .Include(b => b.BoulderHolds).ThenInclude(bh => bh.Hold)
                .Include(b => b.Setters).ThenInclude(s => s.User)
                .Include(b => b.CreatedBy)

                // Boulder carries no query filter of its own — the wall is the only filtered entity
                // in the model — so the id alone used to be the whole check and ANY signed-in caller
                // could read ANY boulder (name, grade, setters, holds) by guessing a guid. Reaching
                // through to db.Walls puts the read back under the membership filter, and picks up
                // the kiosk wall gate with it. Drafts are for members: the anonymous kiosk (Guid.Empty)
                // reads like a share viewer and gets not-found for one; a kiosk acting as a member
                // resolves to that member and keeps them.
                .Where(b => db.Walls.Any(w => w.Id == b.WallId) && (viewerId != Guid.Empty || !b.IsDraft))
                .FirstOrDefaultAsync(b => b.Id == boulderId);

            if (viewerId == Guid.Empty)
            {
                await MaskSettersAsync(db, boulder, shareLink: false);
            }

            await AttachWallWithoutPhotosAsync(db, boulder);
            return boulder;
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    /// <summary>
    /// Sets <c>boulder.Wall</c> from a wall row without its photo blobs. <c>Include(b =&gt; b.Wall)</c> dragged the
    /// ~10 MB photos along on every boulder page load; the page only reads generation and share token.
    /// </summary>
    private static async Task AttachWallWithoutPhotosAsync(BlocwerkDbContext db, Boulder? boulder)
    {
        if (boulder is null)
        {
            return;
        }

        var wall = await db.Walls
            .AsNoTracking()
            .Where(w => w.Id == boulder.WallId)
            .WithoutPhotos()
            .FirstOrDefaultAsync();
        if (wall is not null)
        {
            boulder.Wall = wall;
        }
    }

    public async Task<Boulder?> GetBoulderByShareTokenAsync(Guid boulderId, string shareToken)
    {
        using var op = BlocwerkMetrics.TimeOperation("Boulder.GetByShareToken");
        try
        {
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = Guid.Empty;

            var boulder = await db.Boulders

                // See GetBoulderAsync: split the two collection includes to avoid a cartesian blow-up.
                .AsSplitQuery()
                .AsNoTracking()
                .Include(b => b.BoulderHolds).ThenInclude(bh => bh.Hold)
                .Include(b => b.Attempts.OrderByDescending(a => a.Timestamp)).ThenInclude(a => a.User)
                .Include(b => b.Setters).ThenInclude(s => s.User)
                .Include(b => b.CreatedBy)
                .Where(b => b.Id == boulderId)
                .OnSharedWall(shareToken)
                .FirstOrDefaultAsync();

            await MaskSettersAsync(db, boulder, shareLink: true);
            await AttachWallWithoutPhotosAsync(db, boulder);
            return boulder;
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    public async Task<List<Boulder>> GetBouldersForWallAsync(Guid wallId, bool includeArchived = false)
    {
        using var op = BlocwerkMetrics.TimeOperation("Boulder.GetForWall", wallId);
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = user.Id;

            var query = db.Boulders

                // Split the two collection includes (holds + attempts) to avoid a cartesian blow-up.
                .AsSplitQuery()
                .AsNoTracking()
                .Include(b => b.BoulderHolds)
                .Include(b => b.Attempts)
                .Include(b => b.CreatedBy)

                // Drafts are visible to every wall member (they just can't be logged until published),
                // so no creator-only draft filter here.
                .Where(b => b.WallId == wallId);

            if (!includeArchived)
            {
                query = query.Where(b => !b.IsArchived);
            }

            return await query.OrderByDescending(b => b.CreatedAt).ToListAsync();
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    /// <summary>
    /// The boulder's own marks, one per marked hold, each carrying the generation that hold row
    /// itself lives at — the starting point of the backward walk.
    /// </summary>
    private static async Task<List<(Guid HoldId, HoldType Type, HoldUsage Usage, int OwnGeneration)>>
        LoadBoulderMarksAsync(IQueryable<Boulder> gated, CancellationToken ct)
    {
        var rows = await (
            from b in gated
            from bh in b.BoulderHolds
            select new
            {
                bh.HoldId,
                bh.Type,
                bh.Usage,
                OwnGeneration = bh.Hold.Generation,
            })
            .ToListAsync(ct);

        return rows.Select(r => (r.HoldId, r.Type, r.Usage, r.OwnGeneration)).ToList();
    }
}
