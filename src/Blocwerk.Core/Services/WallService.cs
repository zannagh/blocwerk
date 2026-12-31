using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Public;
using Blocwerk.Core.Telemetry;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services;

public partial class WallService : IWallService
{
    /// <summary>The refusal past <see cref="WallCreationOptions.MaxInGymsPerUser"/>.</summary>
    public const string GymWallLimitMessage = "You own as many walls in gyms as one account may, so delete one you no longer use first.";

    /// <summary>The refusal when an account owns as many home walls as it is allowed (<see cref="Allowances.WallAllowanceRules"/>).</summary>
    public const string WallLimitMessage = "You have as many walls of your own as your account allows. For one more, ask an administrator on the New Wall page of the Blocwerk website.";

    /// <summary>The refusal when somebody tries to change the wall owner's role.</summary>
    public const string OwnerRoleMessage = "The wall owner's role can't be changed.";

    /// <summary>The refusal when an admin tries to give up their own admin role.</summary>
    public const string SelfRoleMessage = "You can't take your own admin role away. Ask another admin.";

    private readonly Access.PublicWallsSwitch publicWalls;

    private readonly HoldSearchJobs? jobs;

    private readonly Recognition.Live.RecognitionPreviews? previews;

    private readonly Recognition.Pull.PullProposer? pullProposer;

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
    private readonly WallTraining.TrainingFileStore? trainingFiles;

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
        IBetaVideoStorage? clipStorage = null,
        WallTraining.TrainingFileStore? trainingFiles = null,
        Recognition.Live.RecognitionPreviews? previews = null,
        Recognition.Pull.PullProposer? pullProposer = null)
    {
        this.previews = previews;
        this.pullProposer = pullProposer;
        this.trainingFiles = trainingFiles;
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
            await LiveWallHolds.WithStaged(db, wallId, currentGeneration, livePanelIds).ToListAsync();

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
}
