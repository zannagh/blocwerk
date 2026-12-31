// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Allowances;
using Blocwerk.Core.Assets.DataDocs;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.Services.Membership;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Gyms;

/// <inheritdoc />
public sealed class GymWallService(
    IDbContextFactory<BlocwerkDbContext> contexts,
    ICurrentUserService currentUser,
    DataDocumentStore documents,
    ILogger<GymWallService> logger,
    IKioskContext? kiosk = null,
    WallCreationOptions? options = null) : IGymWallService
{
    /// <summary>The refusal for anybody but the wall's owner and the gym's admins.</summary>
    public const string NotAllowed = "Only the wall's owner and the gym's admins can take it out of the gym.";

    /// <summary>The refusal when somebody else changed the wall or its gym at the same moment.</summary>
    public const string ChangedMessage = "The wall or its gym changed in the meantime.";

    /// <summary>The refusal when an owner takes out their wall and has no room for one more wall of their own.</summary>
    public const string NoRoomMessage =
        "The wall stays in the gym: you have as many walls of your own as your account allows, so delete one or ask for one more on the New Wall page of the Blocwerk website.";

    /// <inheritdoc />
    public async Task<GymWallState?> StateAsync(Guid wallId, CancellationToken ct = default)
    {
        if (kiosk is { IsKiosk: true } || await TryUserAsync() is not { } user)
        {
            return null;
        }

        await using var db = await contexts.CreateDbContextAsync(ct);
        var wall = await WallAsync(db, wallId, ct);
        if (wall?.Gym is null || !await MayAsync(db, wall, user, ct))
        {
            return null;
        }

        return new GymWallState(wall.Gym.Id, wall.Gym.Name, wall.OwnerId == user.Id);
    }

    /// <inheritdoc />
    public async Task TakeOutAsync(Guid wallId, CancellationToken ct = default)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        KioskGuard.EnsureNotKiosk(kiosk, db, "Taking a wall out of a gym");
        var user = await currentUser.GetCurrentUserAsync();
        var wall = await WallAsync(db, wallId, ct) ?? throw new InvalidOperationException("Wall not found");
        if (!await MayAsync(db, wall, user, ct))
        {
            throw new UnauthorizedAccessException(NotAllowed);
        }

        if (wall.Gym is null)
        {
            return;
        }

        // Under the owner's lock, as adding a wall is: the two can't both take the last place.
        await using var transaction = await LimitLock.HoldPersonAsync(db, wall.OwnerId, ct);
        // A gym's admin puts any wall out; its owner keeps it, also above the allowance.
        if (user.Id == wall.OwnerId)
        {
            await EnsureRoomAsync(db, wall.OwnerId, ct);
        }

        var flagged = await PublicWalls.StoredAsync(db, wallId, ct) is { Flagged: true };
        if (!await PublicWalls.LeaveGymAsync(db, wall, user.Id, logger, ct))
        {
            throw new InvalidOperationException(ChangedMessage);
        }

        // In a hidden gym a wall without its own flag was not public any more: nothing ended for visitors now.
        if (flagged || !wall.Gym.IsHidden)
        {
            db.ActivityLog.Add(new ActivityLogEntry
            {
                WallId = wall.Id, UserId = user.Id, Type = ActivityType.WallMadePrivate, Timestamp = DateTimeOffset.UtcNow,
            });
        }

        // The wall's own activity is closed to the gym's people from here on, so the gym keeps its own record.
        db.GymLog.Add(new GymLogEntry { GymId = wall.Gym.Id, ActorId = user.Id, Type = GymLogType.WallTakenOut, Details = $"wall {wall.Id}" });
        await HandOverKeysAsync(db, wall, ct);
        await db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        documents.Drop(wallId, DocumentAudience.Public);
        logger.LogInformation("Wall {WallId} taken out of gym {GymId} by {UserId}", wallId, wall.Gym.Id, user.Id);
    }

    // Outside its gym the wall counts among its owner's own walls; app admins have no limit.
    private async Task EnsureRoomAsync(BlocwerkDbContext db, Guid ownerId, CancellationToken ct)
    {
        var cap = (options ?? new WallCreationOptions()).MaxOwnedPerUser;
        if (cap > 0 && !await AppAdminGuard.IsAppAdminAsync(db, ownerId, ct)
            && await WallAllowanceRules.OwnedAsync(db, ownerId, ct) >= await WallAllowanceRules.AllowedAsync(db, ownerId, cap, ct))
        {
            throw new UserFacingException(NoRoomMessage);
        }
    }

    private static Task<Wall?> WallAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct) =>
        db.Walls.IgnoreQueryFilters().AsNoTracking().OnlyBoards().Include(w => w.Gym).FirstOrDefaultAsync(w => w.Id == wallId, ct);

    private static async Task<bool> MayAsync(BlocwerkDbContext db, Wall wall, User user, CancellationToken ct) =>
        await db.Users.IgnoreQueryFilters().AnyAsync(u => u.Id == user.Id && u.DeletedAt == null && u.SuspendedAt == null, ct)
        && (wall.OwnerId == user.Id || await GymWallAccess.RoleAsync(db, wall.Id, user.Id, ct) == GymRole.Admin);

    // The wall's tablets and sensors keep working: the keys the gym's people made go to the owner, as a leaving member's do.
    internal static async Task HandOverKeysAsync(BlocwerkDbContext db, Wall wall, CancellationToken ct)
    {
        var makers = await db.ApiKeys.IgnoreQueryFilters()
            .Where(k => k.WallId == wall.Id && k.Scope != ApiKeyScope.User && k.UserId != wall.OwnerId
                && !db.WallMembers.IgnoreQueryFilters().Any(m => m.WallId == wall.Id && m.UserId == k.UserId))
            .Select(k => k.UserId).Distinct().ToListAsync(ct);
        foreach (var maker in makers)
        {
            await WallMembershipEnd.HandWallKeysToOwnerAsync(db, wall, maker, ct);
        }
    }

    private async Task<User?> TryUserAsync()
    {
        try
        {
            return await currentUser.GetCurrentUserAsync();
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
    }
}
