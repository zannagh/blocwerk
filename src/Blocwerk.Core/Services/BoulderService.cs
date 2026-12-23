using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Grades;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Moderation;
using Blocwerk.Core.Public;
using Blocwerk.Core.Telemetry;
using Blocwerk.Core.WallUndo;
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

    public async Task<int?> GetHistoricGenerationAsync(
        Guid boulderId, string? shareToken = null, CancellationToken ct = default)
    {
        using var op = BlocwerkMetrics.TimeOperation("Boulder.GetHistoricGeneration");
        try
        {
            var isShare = !string.IsNullOrEmpty(shareToken);

            // The share path never resolves a viewer: Guid.Empty opens the membership half of the
            // wall filter and the share token below is the whole gate, mirroring
            // GetBoulderByShareTokenAsync. Only the normal path resolves a viewer (and still
            // tolerates an anonymous kiosk, which ResolveViewerIdAsync maps to Guid.Empty).
            var viewerId = isShare ? Guid.Empty : await ResolveViewerIdAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync(ct);
            db.CurrentUserId = viewerId;

            // Neither the share arm nor the anonymous kiosk (Guid.Empty) answers for a draft, as in GetBoulderAsync.
            var gated = isShare
                ? db.Boulders.Where(b => b.Id == boulderId).OnSharedWall(shareToken)

                // Same reach-through as GetBoulderAsync: Boulder carries no filter of its own, so the
                // wall read is what puts this under membership (and the kiosk wall gate).
                : db.Boulders.Where(b => b.Id == boulderId && db.Walls.Any(w => w.Id == b.WallId)
                    && (viewerId != Guid.Empty || !b.IsDraft));

            // One round trip: per boulder hold, its own generation and the generation of each ancestor
            // pointing at it (null when it has none), plus the wall's current generation to compare
            // against. Written as a LEFT JOIN rather than a per-row subquery because the latter needs
            // APPLY, which SQLite — what the tests run on — cannot translate.
            var rows = await (
                from b in gated
                from bh in b.BoulderHolds
                join link in db.HoldGenerationLinks on bh.HoldId equals link.NewHoldId into links
                from link in links.DefaultIfEmpty()
                select new
                {
                    b.Wall.CurrentGeneration,
                    OwnGeneration = bh.Hold.Generation,
                    AncestorGeneration = (int?)link.FromGeneration,
                })
                .ToListAsync(ct);

            if (rows.Count == 0)
            {
                return null;
            }

            // A hold carried into the current generation is a NEW row at that generation, so its own
            // generation says nothing about the change that flagged the boulder — its ancestor's does.
            // Prefer the ancestor's generation wherever there is one; the boulder is offered at the
            // MAX of those, i.e. the newest state that still predates today's wall.
            var resolved = rows.Max(r => r.AncestorGeneration ?? r.OwnGeneration);
            return resolved < rows[0].CurrentGeneration ? resolved : null;
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<BoulderHoldAtGeneration>?> GetBoulderHoldsAtGenerationAsync(
        Guid boulderId, int generation, string? shareToken = null, CancellationToken ct = default)
    {
        using var op = BlocwerkMetrics.TimeOperation("Boulder.GetHoldsAtGeneration");
        try
        {
            var isShare = !string.IsNullOrEmpty(shareToken);

            // Same gate as GetHistoricGenerationAsync: the share path never resolves a viewer, the
            // token IS the gate; the normal path goes through membership (and the kiosk wall gate).
            var viewerId = isShare ? Guid.Empty : await ResolveViewerIdAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync(ct);
            db.CurrentUserId = viewerId;

            // The share arm carries the SAME !IsDraft filter as GetBoulderByShareTokenAsync. Without
            // it a share-token holder who guessed an unpublished boulder's id could read that draft's
            // hold geometry here, which no other read on the share path lets them do.
            var gated = isShare
                ? db.Boulders.Where(b => b.Id == boulderId).OnSharedWall(shareToken)
                : db.Boulders.Where(b => b.Id == boulderId && db.Walls.Any(w => w.Id == b.WallId)
                    && (viewerId != Guid.Empty || !b.IsDraft));

            var wallId = await gated.Select(b => (Guid?)b.WallId).FirstOrDefaultAsync(ct);
            if (wallId is not { } wall)
            {
                // Not readable at all — distinct from a boulder that simply had no holds back then.
                return null;
            }

            var marks = await LoadBoulderMarksAsync(gated, ct);

            // Holds a move took off the boulder still belong to its history: the Then view draws them where they were.
            marks.AddRange((await LoadRemovedMovesAsync(db, gated, ct)).Where(m => marks.All(x => x.HoldId != m.HoldId)));
            if (marks.Count == 0)
            {
                return [];
            }

            var predecessor = await LoadPredecessorMapAsync(db, wall, generation, ct);
            var olderMarks = marks.Where(m => m.OwnGeneration < generation).Select(m => m.HoldId).ToList();
            var liveOlder = await LoadLiveAtGenerationAsync(db, wall, olderMarks, generation, ct);
            var mapped = WalkBackToGeneration(marks, predecessor, generation, liveOlder);
            if (mapped.Count == 0)
            {
                return [];
            }

            return await LoadMappedHoldsAsync(db, wall, generation, mapped, ct);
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

    public async Task<Dictionary<Guid, List<HoldUsageRef>>> GetHoldUsageAsync(Guid wallId)
    {
        using var op = BlocwerkMetrics.TimeOperation("Boulder.GetHoldUsage", wallId);
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = user.Id;

            var rows = await db.BoulderHolds
                .AsNoTracking()
                .Where(bh => bh.Boulder.WallId == wallId && !bh.Boulder.IsArchived)

                // Drafts are visible to every wall member, so no creator-only draft filter here.
                .Select(bh => new
                {
                    bh.BoulderId,
                    bh.HoldId,
                    bh.Type,
                    bh.Usage,
                    bh.Boulder.Name,
                    bh.Boulder.Grade,
                    bh.Boulder.LapGrades,
                    bh.Boulder.IsDraft,
                    bh.Boulder.IsHistoric,
                })
                .ToListAsync();

            // Load the wall's twin links once so membership can be expanded per boulder: a hold used
            // on one panel counts for every twin of that physical hold, and a boulder that saved both
            // twins is resolved to a single most-prominent entry (mirrors the detail viewer). A
            // single-panel wall has no links, so this collapses to the old per-hold-id grouping.
            var links = await db.HoldLinks
                .AsNoTracking()
                .Where(l => l.WallId == wallId)
                .Select(l => new HoldLinkPair(l.HoldAId, l.HoldBId))
                .ToListAsync();

            var usage = new Dictionary<Guid, List<HoldUsageRef>>();
            foreach (var boulder in rows.GroupBy(r => r.BoulderId))
            {
                var first = boulder.First();
                var reconciled = BoulderHoldReconciler.Reconcile(
                    boulder.Select(r => new ReconcilableHold(r.HoldId, r.Type, r.Usage)),
                    links);

                foreach (var physical in reconciled)
                {
                    var reference = new HoldUsageRef(
                        first.BoulderId,
                        first.Name,
                        LapGrades.Label(first.Grade, first.LapGrades),
                        physical.Type,
                        physical.Usage,
                        first.IsDraft,
                        first.IsHistoric);

                    // Emit the boulder under every twin of the physical hold, so a one-sided boulder
                    // reports on the un-saved twin too and both twins show the same resolved Type/Usage.
                    foreach (var holdId in physical.HoldIds)
                    {
                        if (!usage.TryGetValue(holdId, out var refs))
                        {
                            refs = [];
                            usage[holdId] = refs;
                        }

                        refs.Add(reference);
                    }
                }
            }

            return usage.ToDictionary(
                kv => kv.Key,
                kv => kv.Value.OrderBy(r => r.Name).ToList());
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    public async Task<Boulder> ReviseBoulderAsync(
        Guid boulderId,
        List<BoulderHoldInput>? updatedHolds,
        string? name = null,
        string? grade = null,
        bool? kickboardFootholdsOn = null,
        bool? handsFollowFeet = null,
        string? footColorOnly = null,
        bool noMatch = false,
        IReadOnlyList<Guid>? setterUserIds = null,
        string? customRule = null,
        BoulderStyle? styles = null,
        BoulderHoldTypeChange? holdType = null,
        IReadOnlyList<string?>? lapGrades = null,
        bool filledInEarlier = false)
    {
        using var op = BlocwerkMetrics.TimeOperation("Boulder.Revise");
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = user.Id;
            await using var wallVersion = await WallVersionLock.ShareForBoulderAsync(db, boulderId);

            var boulder = await db.Boulders
                .Include(b => b.BoulderHolds)
                .Include(b => b.Setters)
                .FirstOrDefaultAsync(b => b.Id == boulderId);
            if (boulder == null)
            {
                _logger.LogWarning("Revise failed: boulder {BoulderId} not found for user {UserId}", boulderId, user.Id);
                throw new InvalidOperationException("Boulder not found");
            }

            // A boulder's creator may revise it, and so may any of its setters (co-setters) and any
            // wall admin — an admin may revise ANY historic boulder on their wall, not only the ones
            // they set themselves. NOTE: extending revise rights to wall moderators (WallRole.Moderator)
            // is a possible follow-up but deliberately not done here.
            var isCreator = boulder.CreatedByUserId == user.Id;
            var isSetter = boulder.Setters.Any(s => s.UserId == user.Id);
            var isAdmin = !isCreator && !isSetter
                && await WallAdminGuard.IsWallAdminAsync(db, boulder.WallId, user.Id, CancellationToken.None);
            if (!isCreator && !isSetter && !isAdmin)
            {
                _logger.LogWarning(
                    "Revise denied: user {UserId} is neither creator {OwnerUserId}, a setter, nor an admin of wall for boulder {BoulderId}",
                    user.Id, boulder.CreatedByUserId, boulderId);
                throw new UserFacingException(CreatorOrAdminRevisionMessage);
            }

            // A form that only switched the scale sends 6A as "V2", which alone would be read as 5+.
            (grade, lapGrades) = (GradeScale.KeepStored(grade, boulder.Grade), LapGrades.KeepStored(lapGrades, boulder.LapGrades));
            (grade, lapGrades) = await SettleInBetweenAsync(db, boulder.WallId, boulderId, (grade, lapGrades), filledInEarlier);
            if (!boulder.IsHistoric && !boulder.IsDraft)
            {
                // A live/published boulder. An offline replay of an already-applied revise arrives
                // here after the first apply flipped IsHistoric off; if the requested state already
                // matches what is stored, this is that replay: return the boulder unchanged so the
                // queue records a success.
                if (RevisionIsNoOp(boulder, updatedHolds, name, grade, kickboardFootholdsOn, handsFollowFeet, footColorOnly, noMatch, setterUserIds, customRule, styles, holdType, lapGrades))
                {
                    // ...except that reviewing a boulder and concluding nothing needs to change IS
                    // the point of the review: the setter opened it, checked it against the new
                    // photos and signed it off. Clearing the flag here keeps the replay idempotent
                    // anyway, because the first apply already left it false and a second pass then
                    // writes nothing.
                    if (updatedHolds is not null && boulder.NeedsReview)
                    {
                        boulder.NeedsReview = false;
                        await db.SaveChangesAsync();
                        if (wallVersion is not null)
                        {
                            await wallVersion.CommitAsync();
                        }

                        _logger.LogInformation(
                            "Boulder {BoulderId} signed off as reviewed by {UserId} with no other change",
                            boulderId, user.Id);
                    }

                    return boulder;
                }

                // A live boulder that others have already sent used to be locked to name+grade edits
                // only. That block is now lifted for the creator, a setter, or a wall admin: they may
                // re-edit the holds in place even after others' sends (the existing ascents stay
                // attached to the boulder). The guard above already guarantees the reviser is one of
                // those, so this only fires for a non-creator/non-setter/non-admin — a case that is not
                // reachable here but kept explicit so HasBeenSentByOthersAsync and the const keep meaning.
                if (!isCreator && !isSetter && !isAdmin)
                {
                    var sentByOthers = await db.Attempts.AnyAsync(a =>
                        a.BoulderId == boulderId
                        && a.UserId != boulder.CreatedByUserId
                        && (a.Type == AttemptType.Send || a.Type == AttemptType.Flash));
                    if (sentByOthers)
                    {
                        _logger.LogWarning("Revise rejected: boulder {BoulderId} has already been sent by others", boulderId);
                        throw new UserFacingException(SentByOthersRevisionMessage);
                    }
                }
            }

            // null holds = a metadata-only save (name, grade, rules, setters): the stored holds stay as they are, and
            // so does the review state. A historic or draft boulder has no such save, its holds must be supplied.
            if (updatedHolds is null && (boulder.IsHistoric || boulder.IsDraft))
            {
                throw new UserFacingException("Select at least one hold");
            }

            if (updatedHolds is { Count: 0 } && !boulder.IsDraft)
            {
                _logger.LogWarning("Revise rejected: boulder {BoulderId} has no holds", boulderId);
                throw new UserFacingException("Select at least one hold");
            }

            if (!string.IsNullOrWhiteSpace(name))
            {
                ProhibitedWordList.EnsureAllowedChange(name, boulder.Name);
                boulder.Name = name.Trim();
            }

            // "" clears the grade, as "" clears the foot colour; null leaves it alone.
            var (gradeBefore, lapGradesBefore) = (boulder.Grade, boulder.LapGrades);
            if (grade != null)
            {
                boulder.Grade = NormalizeGrade(grade);
            }

            if (lapGrades != null)
            {
                EnsureLapGrades(boulder.Grade, lapGrades);
                boulder.LapGrades = LapGrades.Normalize(lapGrades);
            }
            else if (boulder.Grade is null)
            {
                // No grade, no circuit: also for an older app that clears the grade and knows nothing of lap grades.
                boulder.LapGrades = null;
            }

            await GradeVoteQuery.SettleChangedAsync(db, boulder, gradeBefore, lapGradesBefore);

            if (kickboardFootholdsOn.HasValue)
            {
                boulder.KickboardFootholdsOn = kickboardFootholdsOn.Value;
            }

            if (handsFollowFeet.HasValue)
            {
                boulder.HandsFollowFeet = handsFollowFeet.Value;
            }

            if (footColorOnly != null)
            {
                boulder.FootColorOnly = NormalizeFootColor(footColorOnly);
            }

            boulder.NoMatch = noMatch;

            // Past the creator / setter / admin guard above, so only someone who may edit the boulder
            // can set the rule. null leaves it alone; "" (or blanks) clears it.
            if (customRule != null)
            {
                boulder.CustomRule = BoulderCustomRule.Normalize(customRule, boulder.CustomRule);
            }

            // Null leaves the tags as they are, so a revision from a caller that does not know them (an offline replay,
            // the API) never wipes them; the boulder keeps its row, so they carry into the new generation.
            if (styles.HasValue)
            {
                var next = BoulderStyles.Normalize(styles.Value);
                await WallStyleQueries.EnsureCanAddAsync(db, boulder.WallId, next, boulder.Styles);
                boulder.Styles = next;
            }

            // Null leaves the hold types as they are, like the tags; a change with no types clears them.
            if (holdType is { } change)
            {
                // A stray bit is refused even outside the change's scope, where ApplyTo would drop it unseen.
                if (BoulderHoldTypes.Normalize(change.Types) != change.Types)
                {
                    throw new UserFacingException("Unknown hold type.");
                }

                var nextHoldTypes = change.ApplyTo(boulder.HoldTypes);
                await WallHoldTypeQueries.EnsureCanAddAsync(db, boulder.WallId, nextHoldTypes, boulder.HoldTypes);
                boulder.HoldTypes = nextHoldTypes;
            }

            if (updatedHolds is not null)
            {
                await EnsureHoldsOnWallAsync(db, boulder.WallId, updatedHolds);
                await EnsureHoldsCurrentAsync(db, boulder.WallId, updatedHolds.Select(h => h.HoldId), boulder);
                await EnsureNoUnconfirmedHoldAddedAsync(db, updatedHolds, boulder.BoulderHolds.Select(bh => bh.HoldId).ToList());
                db.BoulderHolds.RemoveRange(boulder.BoulderHolds);
                foreach (var h in EnforceHandsFollowFeet(updatedHolds, boulder.HandsFollowFeet))
                {
                    db.BoulderHolds.Add(new BoulderHold
                    {
                        BoulderId = boulderId,
                        HoldId = h.HoldId,
                        Type = h.Type,
                        Usage = h.Usage,
                    });
                }
            }

            // Replace the setter set when the caller supplied one (null = leave untouched).
            if (setterUserIds != null)
            {
                db.BoulderSetters.RemoveRange(boulder.Setters);
                await AddSettersAsync(db, boulderId, boulder.WallId, setterUserIds);
            }

            // Remapping onto the current hold model resolves both staleness flags (only when holds were supplied).
            if (updatedHolds is not null)
            {
                // Only a boulder an update froze and archived (a hold of it was gone) comes back out of the archive with
                // its revision; one archived by hand stays there. Read before the flags change, so a queued offline
                // revise replayed later decides the same way.
                var backFromUpdate = boulder.IsHistoric && boulder.IsArchived && boulder.ArchivedByUpdate;
                boulder.IsHistoric = false;
                boulder.NeedsReview = false;
                if (backFromUpdate)
                {
                    boulder.IsArchived = false;
                    boulder.ArchivedAt = null;
                    boulder.ArchivedByUpdate = false;
                }

                var wallGeneration = await db.Walls
                    .Where(w => w.Id == boulder.WallId)
                    .Select(w => (int?)w.CurrentGeneration)
                    .FirstOrDefaultAsync();
                if (wallGeneration is { } generation)
                {
                    boulder.Generation = generation;
                }
            }

            await db.SaveChangesAsync();
            if (wallVersion is not null)
            {
                await wallVersion.CommitAsync();
            }

            _logger.LogInformation(
                "Boulder {BoulderId} revised on wall {WallId} by {UserId}",
                boulderId, boulder.WallId, user.Id);

            await _activityLogService.LogAsync(boulder.WallId, boulderId, ActivityType.BoulderRevised);
            return boulder;
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    /// <summary>
    /// True when applying this revise would leave the boulder exactly as it already is, so the
    /// call is a no-op replay of an earlier apply. Only fields the caller actually supplied are
    /// compared, mirroring the "null argument leaves the stored value untouched" contract.
    /// </summary>
    private static bool RevisionIsNoOp(
        Boulder boulder,
        List<BoulderHoldInput>? updatedHolds,
        string? name,
        string? grade,
        bool? kickboardFootholdsOn,
        bool? handsFollowFeet,
        string? footColorOnly,
        bool noMatch,
        IReadOnlyList<Guid>? setterUserIds,
        string? customRule,
        BoulderStyle? styles = null,
        BoulderHoldTypeChange? holdType = null,
        IReadOnlyList<string?>? lapGrades = null)
    {
        var effectiveHandsFollowFeet = handsFollowFeet ?? boulder.HandsFollowFeet;
        if (updatedHolds is not null)
        {
            var target = EnforceHandsFollowFeet(updatedHolds, effectiveHandsFollowFeet)
                .Select(h => (h.HoldId, h.Type, h.Usage))
                .ToHashSet();
            var current = boulder.BoulderHolds
                .Select(h => (h.HoldId, h.Type, h.Usage))
                .ToHashSet();

            if (!current.SetEquals(target))
            {
                return false;
            }
        }

        if (!string.IsNullOrWhiteSpace(name) && boulder.Name != name.Trim())
        {
            return false;
        }

        if (grade != null && boulder.Grade != NormalizeGrade(grade))
        {
            return false;
        }

        if (lapGrades != null && !(boulder.LapGrades ?? []).SequenceEqual(LapGrades.Normalize(lapGrades) ?? []))
        {
            return false;
        }

        if (kickboardFootholdsOn.HasValue && boulder.KickboardFootholdsOn != kickboardFootholdsOn.Value)
        {
            return false;
        }

        if (handsFollowFeet.HasValue && boulder.HandsFollowFeet != handsFollowFeet.Value)
        {
            return false;
        }

        if (footColorOnly != null && boulder.FootColorOnly != NormalizeFootColor(footColorOnly))
        {
            return false;
        }

        // noMatch is a plain bool the revise path always writes (see ReviseBoulderAsync), so a
        // revision that only flips it must not be mistaken for a no-op replay.
        if (boulder.NoMatch != noMatch)
        {
            return false;
        }

        if (customRule != null && boulder.CustomRule != BoulderCustomRule.Normalize(customRule, boulder.CustomRule))
        {
            return false;
        }

        if (styles.HasValue && boulder.Styles != BoulderStyles.Normalize(styles.Value))
        {
            return false;
        }

        if (holdType is { } change && boulder.HoldTypes != change.ApplyTo(boulder.HoldTypes))
        {
            return false;
        }

        // Setters are replaced only when the caller supplied them (null = leave untouched). A
        // supplied set that differs from the stored setters is a real change, not a replay.
        if (setterUserIds != null)
        {
            var targetSetters = setterUserIds.Where(id => id != Guid.Empty).ToHashSet();
            var currentSetters = boulder.Setters.Select(s => s.UserId).ToHashSet();
            if (!currentSetters.SetEquals(targetSetters))
            {
                return false;
            }
        }

        return true;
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

    /// <summary>
    /// Reads the hold rows the walk resolved to and pairs each with the boulder's mark for it. The
    /// generation filter is kept on the read so a mapped id that is somehow newer than that generation
    /// drops out rather than drawing a row from the wrong one (an older row is a hold carried past it).
    /// </summary>
    private static async Task<List<BoulderHoldAtGeneration>> LoadMappedHoldsAsync(
        BlocwerkDbContext db,
        Guid wallId,
        int generation,
        Dictionary<Guid, MappedMark> mapped,
        CancellationToken ct)
    {
        var ids = mapped.Keys.ToList();
        var holds = await db.Holds
            .AsNoTracking()
            .Where(hold => hold.WallId == wallId && ids.Contains(hold.Id) && hold.Generation <= generation)
            .ToListAsync(ct);

        return holds
            .Select(hold => new BoulderHoldAtGeneration(hold, mapped[hold.Id].Type, mapped[hold.Id].Usage)
            {
                // Every one of the boulder's holds that landed on this row, so the caller can tell a
                // hold that genuinely failed to translate from several that converged here.
                SourceHoldIds = mapped[hold.Id].SourceHoldIds,
            })
            .ToList();
    }

    /// <summary>
    /// The wall's hold lineage in force after <paramref name="generation"/>, reduced to ONE backward
    /// step per hold: successor id -&gt; (predecessor id, the generation that predecessor lived at).
    /// </summary>
    /// <remarks>
    /// One round trip, walked in memory: neither provider we run on translates a recursive CTE here
    /// portably, and a wall's link count is in the low thousands. FromGeneration is read off the LINK
    /// rather than off the predecessor hold so the chain still walks through a tombstoned predecessor
    /// (OldHoldId nulled by HoldDeletion).
    /// <para>
    /// A single row can have SEVERAL ancestors — two older holds recorded as becoming one — and only
    /// one backward step can be taken, so the pick is made EXPLICITLY here instead of being left to
    /// the database's result order: that order is unspecified for this query, and letting it decide
    /// meant the historic view could move a boulder onto a different hold between two identical
    /// reads. Tie-break, in order: the latest recorded link first (the closest predecessor in time,
    /// so the walk never jumps over a generation that also has a row for this hold), then the
    /// smallest predecessor id — arbitrary, but identical on every read, machine and provider.
    /// </para>
    /// </remarks>
    private static async Task<Dictionary<Guid, (Guid OldId, int FromGeneration)>> LoadPredecessorMapAsync(
        BlocwerkDbContext db,
        Guid wallId,
        int generation,
        CancellationToken ct)
    {
        var steps = await db.HoldGenerationLinks
            .AsNoTracking()
            .Where(l => l.WallId == wallId
                && l.NewHoldId != null
                && l.OldHoldId != null

                // Every link still in force after the target: one that starts before it too, since a hold
                // on a panel a subset update skipped is carried straight from its own generation (2 -> 4)
                // and was live at every generation in between.
                && l.ToGeneration > generation)
            .Select(l => new { NewId = l.NewHoldId!.Value, OldId = l.OldHoldId!.Value, l.FromGeneration })
            .ToListAsync(ct);

        return steps
            .GroupBy(s => s.NewId)
            .ToDictionary(
                g => g.Key,
                g =>
                {
                    var pick = g.OrderByDescending(s => s.FromGeneration).ThenBy(s => s.OldId).First();
                    return (pick.OldId, pick.FromGeneration);
                });
    }

    /// <summary>
    /// Walks each of the boulder's marked holds back along <paramref name="predecessor"/> until it
    /// sits at <paramref name="generation"/> (or at an older row a link carried past it), and returns the
    /// boulder's marks keyed by the hold id live AT that generation. A hold already there maps to itself; one whose chain runs out before the
    /// target did not exist then and drops out.
    /// </summary>
    /// <remarks>
    /// Several of the boulder's holds can converge on ONE row at the target generation (that row was
    /// later recorded as becoming each of them), so the convergence has to be resolved down to a
    /// single mark. <paramref name="marks"/> is SORTED first rather than resolved in arrival order:
    /// the caller's rows come back in whatever order the provider chose, and first-wins over an
    /// unordered list is not reproducible. The order is the most prominent mark first (Top &gt; Start
    /// &gt; Normal, so the old row is drawn as the start or top it became), then the lower
    /// <see cref="HoldUsage"/>, then the smallest hold id — the last two are arbitrary, but stable.
    /// </remarks>
    private static Dictionary<Guid, MappedMark> WalkBackToGeneration(
        IReadOnlyList<(Guid HoldId, HoldType Type, HoldUsage Usage, int OwnGeneration)> marks,
        IReadOnlyDictionary<Guid, (Guid OldId, int FromGeneration)> predecessor,
        int generation,
        IReadOnlySet<Guid> liveOlderMarks)
    {
        var mapped = new Dictionary<Guid, MappedMark>();
        var sources = new Dictionary<Guid, List<Guid>>();
        var ordered = marks
            .OrderByDescending(m => m.Type)
            .ThenBy(m => m.Usage)
            .ThenBy(m => m.HoldId);

        foreach (var mark in ordered)
        {
            var cursor = mark.HoldId;
            var cursorGeneration = mark.OwnGeneration;
            while (cursorGeneration > generation
                && predecessor.TryGetValue(cursor, out var step)

                // Each hop must move strictly back in time: a malformed link (or a cycle) would
                // otherwise spin here forever on a page load.
                && step.FromGeneration < cursorGeneration)
            {
                cursor = step.OldId;
                cursorGeneration = step.FromGeneration;
            }

            // A row at the target is the hold then. A row OLDER than the target counts when a link led
            // here (that link reaches past the target, so the row was still live at it: a panel the update
            // before skipped), or when the boulder's own row was still live then (its panel not yet re-shot).
            if (cursorGeneration > generation
                || (cursorGeneration < generation && cursor == mark.HoldId && !liveOlderMarks.Contains(cursor)))
            {
                continue;
            }

            // The marks are pre-sorted, so the first one to reach a row is already the winner. A
            // later mark reaching the same row is a CONVERGENCE, not a failure: it is recorded as a
            // second source so the caller does not count it as a hold with no match.
            if (!sources.TryGetValue(cursor, out var reached))
            {
                reached = [];
                sources[cursor] = reached;
                mapped[cursor] = new MappedMark(mark.Type, mark.Usage, reached);
            }

            reached.Add(mark.HoldId);
        }

        return mapped;
    }
}
