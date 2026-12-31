// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Assets;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Moderation;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Gyms;

/// <inheritdoc cref="IGymService"/>
public sealed partial class GymService(
    IDbContextFactory<BlocwerkDbContext> contexts,
    ICurrentUserService currentUser,
    PublicWallsSwitch publicWalls,
    Assets.DataDocs.DataDocumentStore documents,
    ILogger<GymService> logger,
    IKioskContext? kiosk = null,
    GymCreationOptions? limits = null,
    IPushNotificationService? push = null,
    IBetaVideoStorage? clipStorage = null) : IGymService, IGymInvitationService
{
    /// <summary>The gyms on one page; a larger limit is cut to this. Also the most a search answers.</summary>
    public const int MaxPageSize = 50;

    /// <summary>The last page served (zero-based).</summary>
    public const int MaxPage = 19;

    /// <summary>The answer for a gym that does not exist or is hidden from the caller.</summary>
    public const string NotFoundMessage = "Gym not found";

    /// <summary>The refusal of a missing or too long name or address.</summary>
    public const string NameAndAddressMessage = "A gym needs a name (at most 256 characters) and an address (at most 512).";

    /// <summary>The refusal of a crag.</summary>
    public const string CragMessage = "Crags can't be added yet.";

    /// <summary>The refusal of coordinates that are half given or off the globe.</summary>
    public const string CoordinatesMessage = "Give latitude (-90 to 90) and longitude (-180 to 180) together, or neither.";

    /// <summary>The refusal of adding a gym where only app admins may (the limit is 0).</summary>
    public const string AppAdminsOnlyMessage = "Only the app's admins can add a gym.";

    /// <summary>The refusal past <see cref="GymCreationOptions.MaxPerUser"/>.</summary>
    public const string LimitMessage = "You run as many gyms as one account may add, so suggest this one instead and an administrator will look at it.";

    /// <summary>The answer for a new gym somebody else has dealt with.</summary>
    public const string AlreadyLookedAtMessage = "Somebody else has looked at this gym already.";

    /// <summary>The warning about a gym that is listed already.</summary>
    public const string TwinMessage = "A gym of this name is listed in this town already: open that one, or add yours anyway if it is another.";

    /// <summary>The refusal of anybody but an app admin linking a gym to TopLogger.</summary>
    public const string ExternalGymMessage = "Only the app's admins can link a gym to TopLogger, so send it without externalGymId.";

    /// <summary>The refusal to delete a gym when the typed name is not its name.</summary>
    public const string NameMismatchMessage = "That isn't the gym's name. Type it as it is now.";

    /// <summary>The refusal to delete a gym that has sections: what climbers wrote there would go with it.</summary>
    public const string NotHiddenMessage = "Hide the gym first. Only a hidden gym can be deleted.";

    /// <inheritdoc />
    public async Task<GymView?> GetAsync(Guid gymId, CancellationToken ct = default)
    {
        var (db, userId) = await OpenReaderAsync(ct);
        await using var held = db;
        var appAdmin = userId != Guid.Empty && await AppAdminGuard.IsAppAdminAsync(db, userId, ct);
        return await Views(db, db.Gyms.Where(g => g.Id == gymId && (!g.IsHidden || appAdmin || g.Members.Any(m => m.UserId == userId))), userId)
            .FirstOrDefaultAsync(ct);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<GymView>> MineAsync(CancellationToken ct = default)
    {
        var (db, userId) = await OpenReaderAsync(ct);
        await using var held = db;
        return userId == Guid.Empty
            ? []
            : await Views(db, db.Gyms.Where(g => g.Members.Any(m => m.UserId == userId)).OrderBy(g => g.Name).ThenBy(g => g.Id), userId).ToListAsync(ct);
    }

    /// <inheritdoc />
    public async Task<GymPage> ListAsync(int page, int limit, CancellationToken ct = default)
    {
        page = Math.Clamp(page, 0, MaxPage);
        limit = Math.Clamp(limit, 1, MaxPageSize);
        var (db, userId) = await OpenReaderAsync(ct);
        await using var held = db;

        // One more than the page, to know whether another follows.
        var rows = await Views(db, db.Gyms.Where(g => !g.IsHidden).OrderBy(g => g.Name).ThenBy(g => g.Id).Skip(page * limit).Take(limit + 1), userId)
            .ToListAsync(ct);
        return new GymPage(rows.Take(limit).ToList(), rows.Count > limit && page < MaxPage ? page + 1 : null);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<GymView>> SearchAsync(string? name, string? town, CancellationToken ct = default)
    {
        var (db, userId) = await OpenReaderAsync(ct);
        await using var held = db;
        var term = name?.Trim().ToLowerInvariant() ?? string.Empty;
        var place = town?.Trim().ToLowerInvariant() ?? string.Empty;
        if (term.Length is < 2 or > Gym.NameMaxLength || place.Length > Gym.AddressMaxLength)
        {
            return [];
        }

        return await Views(
                db,
                db.Gyms.Where(g => !g.IsHidden && g.Name.ToLower().Contains(term) && (place == string.Empty || g.Address.ToLower().Contains(place)))
                    .OrderBy(g => g.Name).ThenBy(g => g.Id).Take(MaxPageSize),
                userId)
            .ToListAsync(ct);
    }

    /// <inheritdoc />
    public async Task<GymView> UpdateAsync(Guid gymId, GymDraft draft, CancellationToken ct = default)
    {
        var (name, address) = Validate(draft);
        var (db, user) = await OpenAsync("Changing a gym", ct);
        await using var held = db;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await GymRoleLock.TakeLiveAsync(db, gymId, ct);
        var gym = await GymForAsync(db, gymId, user.Id, adminsOnly: true, ct);
        var link = draft.ExternalGymId;
        if (!await AppAdminGuard.IsAppAdminAsync(db, user.Id, ct))
        {
            // Left out, the link stays as it is; only an app admin changes it.
            link = link is null || link == gym.ExternalGymId ? gym.ExternalGymId : throw new UserFacingException(ExternalGymMessage);
        }
        else if (link != gym.ExternalGymId)
        {
            await EnsureExternalGymAsync(db, link, ct);
        }

        (gym.Name, gym.Address, gym.Latitude, gym.Longitude, gym.ExternalGymId, gym.UpdatedAt) =
            (name, address, draft.Latitude, draft.Longitude, link, DateTimeOffset.UtcNow);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return await ViewOfAsync(db, gym, user.Id, gym.Members.FirstOrDefault(m => m.UserId == user.Id)?.Role, ct);
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<GymWallView>> WallsAsync(Guid gymId, CancellationToken ct = default)
    {
        var (db, userId) = await OpenReaderAsync(ct);
        await using var held = db;
        var gym = await GymForAsync(db, gymId, userId, adminsOnly: null, ct);

        // The caller's own: the wall filter lets in a member of the wall and a maintainer of the gym. Read first, as
        // lifting the filter for the public ones would lift it inside a subquery too. Nobody signed in has none: the
        // filtered set is not asked at all without a person.
        var mine = userId == Guid.Empty ? [] : await db.Walls.Where(w => w.GymId == gymId).Select(w => w.Id).ToListAsync(ct);
        var open = publicWalls.Enabled && !gym.IsHidden;
        var rows = await db.Walls.IgnoreQueryFilters().AsNoTracking()
            .OnlyBoards().Where(w => w.GymId == gymId && !w.IsDemo && (mine.Contains(w.Id) || (open && !w.UnderMaintenance)))
            .OrderBy(w => w.Name).ThenBy(w => w.Id)
            .Select(w => new { w.Id, w.Name })
            .ToListAsync(ct);
        var covers = await CoverPhotoShas.ReadAsync(db, db.Walls.IgnoreQueryFilters(), [.. rows.Select(w => w.Id)], ct);
        return rows.Select(w => new GymWallView(w.Id, w.Name, covers.GetValueOrDefault(w.Id))).ToList();
    }

    private static IQueryable<GymView> Views(BlocwerkDbContext db, IQueryable<Gym> gyms, Guid userId) => gyms.AsNoTracking().Select(g => new GymView(
        g.Id, g.Name, g.Kind, g.Address, g.Latitude, g.Longitude, g.ExternalGymId, g.IsHidden, g.OwnerId == userId,
        g.Members.Where(m => m.UserId == userId).Select(m => (GymRole?)m.Role).FirstOrDefault(),
        g.ExternalGymId != null && db.ExternalAscents.Any(a => a.UserId == userId && a.ExternalGymId == g.ExternalGymId),
        g.ClimbersAddBoulders));

    private static async Task<GymView> ViewOfAsync(BlocwerkDbContext db, Gym g, Guid userId, GymRole? role, CancellationToken ct) =>
        new(g.Id, g.Name, g.Kind, g.Address, g.Latitude, g.Longitude, g.ExternalGymId, g.IsHidden, g.OwnerId == userId, role,
            g.ExternalGymId is { } linked && await db.ExternalAscents.AnyAsync(a => a.UserId == userId && a.ExternalGymId == linked, ct), g.ClimbersAddBoulders, g.OnlyOwnRunners);

    /// <summary>The name and address trimmed and allowed, or the refusal; a request for a gym is held to the same.</summary>
    internal static (string Name, string Address) Validate(GymDraft draft)
    {
        var (name, address) = (draft.Name?.Trim(), draft.Address?.Trim());
        if (string.IsNullOrEmpty(name) || name.Length > Gym.NameMaxLength || string.IsNullOrEmpty(address) || address.Length > Gym.AddressMaxLength)
        {
            throw new UserFacingException(NameAndAddressMessage);
        }

        if (draft.Kind != GymKind.Gym)
        {
            throw new UserFacingException(CragMessage);
        }

        if ((draft.Latitude is null) != (draft.Longitude is null) || draft.Latitude is < -90 or > 90 || draft.Longitude is < -180 or > 180)
        {
            throw new UserFacingException(CoordinatesMessage);
        }

        ProhibitedWordList.EnsureAllowed(name, address);
        return (name, address);
    }

    private static async Task EnsureExternalGymAsync(BlocwerkDbContext db, Guid? externalGymId, CancellationToken ct)
    {
        if (externalGymId is { } id && !await db.ExternalGyms.AnyAsync(e => e.Id == id, ct))
        {
            throw new UserFacingException("The linked TopLogger gym does not exist.");
        }
    }

    // The caller and a context of theirs. Signed out, suspended or deleted: refused before anything is read.
    private async Task<(BlocwerkDbContext Db, User User)> OpenAsync(string? write, CancellationToken ct)
    {
        var user = await currentUser.GetCurrentUserAsync();
        if (user.IsSuspended || user.DeletedAt is not null)
        {
            throw new UnauthorizedAccessException("This account can't use gyms.");
        }

        if (write is not null)
        {
            KioskGuard.EnsureNotKiosk(kiosk, write);
        }

        var db = await contexts.CreateDbContextAsync(ct);
        db.CurrentUserId = user.Id;
        return (db, user);
    }

    // A reader and a context of theirs. Nobody signed in reads too, as nobody (the empty id, which is no member, no
    // maintainer and no app admin), while the installation's public walls are switched on: what is not hidden of a gym
    // is public. A suspended or deleted account reads the same public data, as nobody and never through its own roles
    // (the web's current-user service refuses it before, which lands in the same place).
    private async Task<(BlocwerkDbContext Db, Guid UserId)> OpenReaderAsync(CancellationToken ct)
    {
        User? user;
        try
        {
            user = await currentUser.GetCurrentUserAsync();
        }
        catch (UnauthorizedAccessException) when (publicWalls.Enabled)
        {
            user = null;
        }

        if (user is { IsSuspended: true } or { DeletedAt: not null })
        {
            user = publicWalls.Enabled ? null : throw new UnauthorizedAccessException("This account can't use gyms.");
        }

        var db = await contexts.CreateDbContextAsync(ct);
        db.CurrentUserId = user?.Id ?? Guid.Empty;
        return (db, user?.Id ?? Guid.Empty);
    }

    // The gym with its roles, tracked. Hidden, it is there only for its maintainers and app admins. adminsOnly true asks
    // for an admin, false for any maintainer, null for nobody in particular; an app admin passes each.
    private static async Task<Gym> GymForAsync(BlocwerkDbContext db, Guid gymId, Guid userId, bool? adminsOnly, CancellationToken ct)
    {
        var appAdmin = await AppAdminGuard.IsAppAdminAsync(db, userId, ct);
        var gym = await db.Gyms.Include(g => g.Members).FirstOrDefaultAsync(g => g.Id == gymId, ct);
        var role = gym?.Members.FirstOrDefault(m => m.UserId == userId)?.Role;
        if (gym is null || (gym.IsHidden && role is null && !appAdmin))
        {
            throw new InvalidOperationException(NotFoundMessage);
        }

        if (!appAdmin && adminsOnly is { } admins && (admins ? role != GymRole.Admin : role is null))
        {
            throw new UnauthorizedAccessException($"User {userId} does not maintain gym {gymId}.");
        }

        return gym;
    }
}
