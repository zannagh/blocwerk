using System.Linq.Expressions;
using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Public;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services;

public interface IActivityLogService
{
    Task LogAsync(Guid wallId, Guid? boulderId, ActivityType type, string? details = null);

    /// <summary>
    /// Logs a wall-level entry by the session user about a member (<paramref name="subjectUserId"/>), e.g. "removed X"
    /// or "X left". The member is stored by id, not by name, so their name follows a rename or an erased account.
    /// </summary>
    Task LogAboutMemberAsync(Guid wallId, ActivityType type, Guid subjectUserId);

    /// <summary>
    /// Logs an entry attributed to the Ghost system row instead of to a session user.
    /// </summary>
    /// <remarks>
    /// Exists for the one caller that has no session user to resolve: a boulder set at an unattended
    /// kiosk tablet. It takes NO user id — an earlier draft did, which put "attribute this entry to
    /// any user id you like, no authorisation performed" on an interface injected into a dozen
    /// components for the sake of a single call site. The attribution is baked in instead, so the
    /// primitive that exists is exactly the one that is needed and there is nothing here to misuse.
    /// It performs no authorisation of its own — the caller must already have proven it may write to
    /// the wall (see <c>BoulderService.EnsureAnonymousKioskCreateAllowedAsync</c>).
    /// </remarks>
    Task LogAsGhostAsync(Guid wallId, Guid? boulderId, ActivityType type, string? details = null);

    /// <summary>
    /// A wall's activity, newest first. The caller must be a member of the wall, or pass the
    /// wall's <paramref name="shareToken"/> for the anonymous share-link view. A kiosk tablet with
    /// nobody picked reads activity per boulder only, never this wall-wide log.
    /// </summary>
    /// <exception cref="UnauthorizedAccessException">The caller may not read this wall.</exception>
    Task<(List<ActivityLogEntry> Items, int TotalCount)> GetWallActivityAsync(
        Guid wallId,
        int page = 0,
        int pageSize = 20,
        string? shareToken = null);

    /// <summary>
    /// One boulder's activity, newest first. The caller must be a member of the boulder's wall, be
    /// that wall's kiosk tablet with nobody picked (a published, unarchived boulder only, under
    /// <see cref="KioskActivityVisibility"/>, bylined per <see cref="KioskBylines"/>), or pass that wall's <paramref name="shareToken"/> for
    /// the anonymous share-link view.
    /// </summary>
    /// <exception cref="UnauthorizedAccessException">The caller may not read this boulder.</exception>
    Task<(List<ActivityLogEntry> Items, int TotalCount)> GetBoulderActivityAsync(
        Guid boulderId,
        int page = 0,
        int pageSize = 5,
        string? shareToken = null);
}

public class ActivityLogService : IActivityLogService
{
    private readonly IDbContextFactory<BlocwerkDbContext> _dbContextFactory;
    private readonly ICurrentUserService _currentUserService;
    private readonly IKioskContext? _kioskContext;

    public ActivityLogService(
        IDbContextFactory<BlocwerkDbContext> dbContextFactory,
        ICurrentUserService currentUserService,
        IKioskContext? kioskContext = null)
    {
        _dbContextFactory = dbContextFactory;
        _currentUserService = currentUserService;
        _kioskContext = kioskContext;
    }

    public async Task LogAsync(Guid wallId, Guid? boulderId, ActivityType type, string? details = null)
    {
        var user = await _currentUserService.GetCurrentUserAsync();
        await WriteAsync(wallId, boulderId, type, user.Id, details);
    }

    public Task LogAsGhostAsync(Guid wallId, Guid? boulderId, ActivityType type, string? details = null)
    {
        return WriteAsync(wallId, boulderId, type, GhostUser.Id, details);
    }

    public async Task LogAboutMemberAsync(Guid wallId, ActivityType type, Guid subjectUserId)
    {
        var user = await _currentUserService.GetCurrentUserAsync();
        await WriteAsync(wallId, null, type, user.Id, null, subjectUserId);
    }

    /// <summary>
    /// The single insert both public entry points funnel through. Private on purpose: the arbitrary
    /// user id lives here, where nothing outside this class can reach it.
    /// </summary>
    private async Task WriteAsync(Guid wallId, Guid? boulderId, ActivityType type, Guid userId, string? details, Guid? subjectUserId = null)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync();
        await GymClimberAccess.OpenAsync(db, wallId, userId, SectionAccess.TakePart);

        db.ActivityLog.Add(new ActivityLogEntry
        {
            WallId = wallId,
            BoulderId = boulderId,
            UserId = userId,
            Type = type,
            Details = details,
            SubjectUserId = subjectUserId,
        });

        await db.SaveChangesAsync();
    }

    public async Task<(List<ActivityLogEntry> Items, int TotalCount)> GetWallActivityAsync(
        Guid wallId,
        int page = 0,
        int pageSize = 20,
        string? shareToken = null)
    {
        shareToken = await UsableAsync(shareToken);
        var reader = await OpenReadableAsync(shareToken);
        await using var db = reader.Db;

        if (reader.RestingKiosk || !await CanReadWallAsync(reader, wallId, shareToken))
        {
            throw new UnauthorizedAccessException($"Wall {wallId} is not readable by this caller.");
        }

        return await PageAsync(db, a => a.WallId == wallId, restingKioskWall: null, page, pageSize, forOutsider: !string.IsNullOrEmpty(shareToken));
    }

    public async Task<(List<ActivityLogEntry> Items, int TotalCount)> GetBoulderActivityAsync(
        Guid boulderId,
        int page = 0,
        int pageSize = 5,
        string? shareToken = null)
    {
        shareToken = await UsableAsync(shareToken);
        var reader = await OpenReadableAsync(shareToken);
        await using var db = reader.Db;

        // The log carries usernames, so it must not be readable for a boulder the caller cannot
        // see. Resolve the boulder's wall under the same gate the boulder itself uses, rather than
        // trusting the caller-supplied id: the entries themselves are not filtered by anything.
        var boulder = await db.Boulders
            .AsNoTracking()
            .Where(b => b.Id == boulderId)
            .Select(b => new { b.WallId, b.IsDraft, b.IsArchived })
            .FirstOrDefaultAsync();

        // A share viewer never sees a draft boulder, so it must not see a draft's log either; the
        // resting kiosk sees neither a draft nor an archived boulder's.
        if (boulder is null
            || (!string.IsNullOrEmpty(shareToken) && boulder.IsDraft)
            || (reader.RestingKiosk && (boulder.IsDraft || boulder.IsArchived))
            || !await CanReadWallAsync(reader, boulder.WallId, shareToken))
        {
            throw new UnauthorizedAccessException($"Boulder {boulderId} is not readable by this caller.");
        }

        // The climb date is for members: not a share viewer, the resting kiosk, a guest of the wall or a visitor.
        var includeAttempt = string.IsNullOrEmpty(shareToken) && !reader.RestingKiosk && await IsFullMemberAsync(db, boulder.WallId);
        return await PageAsync(
            db, a => a.BoulderId == boulderId, reader.RestingKiosk ? boulder.WallId : null, page, pageSize, includeAttempt, forOutsider: reader.RestingKiosk || !string.IsNullOrEmpty(shareToken));
    }

    // The context carries the signed-in caller. A public wall's visitor reads it without a role; a gym role counts as
    // the same role on the gym's walls (GymWallAccess).
    private static async Task<bool> IsFullMemberAsync(BlocwerkDbContext db, Guid wallId)
    {
        var userId = db.CurrentUserId;
        var wall = await db.Walls.AsNoTracking()
            .Where(w => w.Id == wallId)
            .Select(w => new { w.OwnerId, Role = w.Members.Where(m => m.UserId == userId).Select(m => (WallRole?)m.Role).FirstOrDefault() })
            .FirstOrDefaultAsync();
        if (wall is null || userId == Guid.Empty)
        {
            return false;
        }

        var role = GymWallAccess.Effective(wall.Role, await GymWallAccess.RoleAsync(db, wallId, userId));
        return wall.OwnerId == userId || role is not (null or WallRole.Guest);
    }

    // On a public wall a share link opens no log: it carries names (PublicWalls.IsLinkOfAsync).
    private async Task<string?> UsableAsync(string? shareToken)
    {
        if (string.IsNullOrEmpty(shareToken))
        {
            return null;
        }

        await using var db = await _dbContextFactory.CreateDbContextAsync();
        return await PublicWalls.IsLinkOfAsync(db, shareToken) ? null : shareToken;
    }

    /// <summary>
    /// A share token takes the anonymous path (the wall filter must stay open for it to resolve
    /// the wall at all); without one the caller has to be signed in, and the context carries their
    /// id so the wall query filter becomes the membership check. The one exception is a kiosk
    /// tablet with nobody picked: it reads its own wall like a share viewer, never another.
    /// </summary>
    private async Task<(BlocwerkDbContext Db, bool RestingKiosk)> OpenReadableAsync(string? shareToken)
    {
        var currentUserId = Guid.Empty;
        var restingKiosk = false;
        if (string.IsNullOrEmpty(shareToken))
        {
            try
            {
                currentUserId = (await _currentUserService.GetCurrentUserAsync()).Id;
            }
            catch (UnauthorizedAccessException) when (KioskViewing.ViewableWallId(_kioskContext) is not null)
            {
                restingKiosk = true;
            }
        }

        var db = await _dbContextFactory.CreateDbContextAsync();
        db.CurrentUserId = currentUserId;
        return (db, restingKiosk);
    }

    private async Task<bool> CanReadWallAsync((BlocwerkDbContext Db, bool RestingKiosk) reader, Guid wallId, string? shareToken)
    {
        if (!string.IsNullOrEmpty(shareToken))
        {
            return (await WallReadGrants.ForShareTokenAsync(reader.Db.Walls, wallId, shareToken)).IsGranted;
        }

        // Guid.Empty opens the membership half of the filter, so the kiosk's own wall is checked
        // here and not left to the context's kiosk stamp alone.
        if (reader.RestingKiosk && !KioskViewing.AllowsAnonymousViewOf(_kioskContext, wallId))
        {
            return false;
        }

        // CurrentUserId is the signed-in caller (or the resting kiosk) here, so the wall query filter is the check.
        return await reader.Db.Walls.AnyAsync(w => w.Id == wallId);
    }

    private async Task<(List<ActivityLogEntry> Items, int TotalCount)> PageAsync(
        BlocwerkDbContext db,
        Expression<Func<ActivityLogEntry, bool>> predicate,
        Guid? restingKioskWall,
        int page,
        int pageSize,
        bool includeAttempt = false,
        bool forOutsider = false)
    {
        // The resting kiosk reads one published, unarchived boulder's log here (checked by the caller), which is all of
        // KioskActivityVisibility a boulder's entries are subject to; only the bylines differ.
        var query = db.ActivityLog
            .AsNoTracking()
            .Where(predicate)
            .Include(a => a.User)
            .Include(a => a.SubjectUser)
            .AsQueryable();
        if (forOutsider)
        {
            query = query.Where(ModerationLog.NotForOutsiders);
        }

        if (includeAttempt)
        {
            query = query.Include(a => a.Attempt);
        }

        var total = await query.CountAsync();
        var items = await query.OrderByDescending(a => a.Timestamp).Skip(page * pageSize).Take(pageSize).ToListAsync();
        if (restingKioskWall is { } wallId)
        {
            await MaskForKioskAsync(db, wallId, items, _kioskContext);
        }

        return (items, total);
    }

    // The resting tablet names consenting members and the setters of setting entries only (KioskBylines). On a public wall
    // a visitor link names those setters only when they share their info.
    private static async Task MaskForKioskAsync(BlocwerkDbContext db, Guid wallId, List<ActivityLogEntry> items, IKioskContext? kiosk)
    {
        var consented = await KioskBylines.ConsentedAsync(db, wallId, kiosk);
        var setters = await PublicWallSetters.ApplyAsync(db, wallId, kiosk, shareLink: false)
            ? await PublicSetterCredits.SharingAsync(db, wallId, items.Select(i => i.UserId).ToHashSet(), default)
            : null;
        foreach (var item in items)
        {
            if (setters is not null && KioskBylines.KeepsName(item.Type))
            {
                item.User = PublicWallSetters.Shown(item.User, item.UserId, setters);
                item.UserId = item.User.Id;
                continue;
            }

            item.User = KioskBylines.Mask(item.User, consented.Contains(item.UserId) || KioskBylines.KeepsName(item.Type));
            item.UserId = item.User.Id == Guid.Empty ? Guid.Empty : item.UserId;
        }
    }
}
