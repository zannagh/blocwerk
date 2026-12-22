// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Assets.DataDocs;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Gyms;

/// <summary>The gym's admins and moderators, and what app admins do to a gym. Each change is saved with its audit entry.</summary>
public sealed partial class GymService
{
    /// <summary>The refusal of changing or removing the owner's role.</summary>
    public const string OwnerMessage = "The gym's owner stays an admin. Hand the gym over first.";

    /// <summary>The answer for a person who is no maintainer, or an account that does not exist.</summary>
    public const string MemberNotFoundMessage = "Member not found";

    /// <inheritdoc />
    public async Task<IReadOnlyList<GymMemberView>> MembersAsync(Guid gymId, CancellationToken ct = default)
    {
        var (db, user) = await OpenAsync(null, ct);
        await using var held = db;
        var gym = await GymForAsync(db, gymId, user.Id, adminsOnly: false, ct);

        // Past the hidden-accounts filter, which would leave a hidden maintainer without a name: an app admin reads the
        // name, everybody else the placeholder.
        var named = await AppAdminGuard.IsAppAdminAsync(db, user.Id, ct);
        var rows = await db.GymMembers.IgnoreQueryFilters().AsNoTracking().Where(m => m.GymId == gymId).OrderBy(m => m.CreatedAt)
            .Select(m => new { m.UserId, m.User.DisplayName, m.User.CustomDisplayName, m.Role })
            .ToListAsync(ct);
        return rows
            .Select(m => new GymMemberView(
                m.UserId,
                !named && m.UserId != user.Id && db.IsListedAsHidden(m.UserId)
                    ? PlaceholderIdentity.DisplayName
                    : string.IsNullOrWhiteSpace(m.CustomDisplayName) ? m.DisplayName : m.CustomDisplayName,
                m.Role,
                m.UserId == gym.OwnerId))
            .ToList();
    }

    /// <inheritdoc />
    public async Task SetMemberAsync(Guid gymId, Guid userId, GymRole role, CancellationToken ct = default)
    {
        var (db, user) = await OpenAsync("Changing a gym's maintainers", ct);
        await using var held = db;
        var gym = await GymForAsync(db, gymId, user.Id, adminsOnly: true, ct);
        if (userId == gym.OwnerId || !Enum.IsDefined(role))
        {
            throw new UserFacingException(userId == gym.OwnerId ? OwnerMessage : "role must be Admin or Moderator.");
        }

        await EnsureLiveAsync(db, userId, ct);
        await EnsureReachableAsync(db, user.Id, userId, ct);
        Grant(db, gym, userId, role);
        Log(db, gym, user.Id, GymLogType.MemberSet, userId, role.ToString());
        await db.SaveChangesAsync(ct);
    }

    /// <inheritdoc />
    public async Task RemoveMemberAsync(Guid gymId, Guid userId, CancellationToken ct = default)
    {
        var (db, user) = await OpenAsync("Changing a gym's maintainers", ct);
        await using var held = db;
        var gym = await GymForAsync(db, gymId, user.Id, adminsOnly: userId == user.Id ? false : true, ct);
        if (userId == gym.OwnerId)
        {
            throw new UserFacingException(OwnerMessage);
        }

        var member = gym.Members.FirstOrDefault(m => m.UserId == userId) ?? throw new InvalidOperationException(MemberNotFoundMessage);
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        db.GymMembers.Remove(member);
        Log(db, gym, user.Id, GymLogType.MemberRemoved, userId, null);
        await db.SaveChangesAsync(ct);

        // Their open streams on the gym's walls decide again now, not at the next periodic check.
        await GymWallRevocation.MemberRemovedAsync(db, await GymWallRevocation.WallsAsync(db, gymId, ct), userId, member.Role, logger);
        await transaction.CommitAsync(ct);
    }

    /// <inheritdoc />
    public async Task HandOverAsync(Guid gymId, Guid newOwnerId, CancellationToken ct = default)
    {
        var (db, gym, admin) = await AsAppAdminAsync(gymId, "Handing a gym over", ct);
        await using var held = db;
        await EnsureLiveAsync(db, newOwnerId, ct);
        if (gym.OwnerId == newOwnerId)
        {
            return;
        }

        var former = gym.OwnerId;
        (gym.OwnerId, gym.UpdatedAt) = (newOwnerId, DateTimeOffset.UtcNow);
        Grant(db, gym, newOwnerId, GymRole.Admin);
        Log(db, gym, admin, GymLogType.HandedOver, newOwnerId, $"from {former}");
        await db.SaveChangesAsync(ct);
        logger.LogWarning("Gym {GymId} handed over from {FormerOwnerId} to {OwnerId} by {AdminId}", gymId, former, newOwnerId, admin);
    }

    /// <inheritdoc />
    public async Task SetHiddenAsync(Guid gymId, bool hidden, CancellationToken ct = default)
    {
        var (db, gym, admin) = await AsAppAdminAsync(gymId, "Hiding a gym", ct);
        await using var held = db;
        if (gym.IsHidden != hidden)
        {
            gym.IsHidden = hidden;
            Log(db, gym, admin, hidden ? GymLogType.Hidden : GymLogType.Shown, null, null);
            if (!hidden)
            {
                await Access.PublicWalls.NoteShownGymAsync(db, gymId, ct);
            }

            await SaveAndCloseWallsAsync(db, gymId, ct);
            logger.LogWarning("Gym {GymId} {Change} by {AdminId}", gymId, hidden ? "hidden" : "shown", admin);
        }
    }

    /// <inheritdoc />
    public async Task DeleteAsync(Guid gymId, CancellationToken ct = default)
    {
        var (db, gym, admin) = await AsAppAdminAsync(gymId, "Deleting a gym", ct);
        await using var held = db;

        // Its walls stay, as home walls of their owners: the database clears their GymId.
        db.Gyms.Remove(gym);
        await SaveAndCloseWallsAsync(db, gymId, ct);
        logger.LogWarning("Gym {GymId} ({Name}) deleted by {AdminId}", gymId, gym.Name, admin);
    }

    // Saves a change that takes the gym's walls away from visitors (hidden, deleted) or gives them back (shown), and
    // tells the walls' viewers in the same transaction, as making a wall private does: wall.updated, so open streams
    // decide again, and the walls' public documents dropped.
    private async Task SaveAndCloseWallsAsync(BlocwerkDbContext db, Guid gymId, CancellationToken ct)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var walls = await GymWallRevocation.WallsAsync(db, gymId, ct);
        await db.SaveChangesAsync(ct);
        await GymWallRevocation.ClosedAsync(db, walls, logger, ct);
        await transaction.CommitAsync(ct);
        foreach (var wall in walls)
        {
            documents.Drop(wall.Id, DocumentAudience.Public);
        }
    }

    private static void Grant(BlocwerkDbContext db, Gym gym, Guid userId, GymRole role)
    {
        if (gym.Members.FirstOrDefault(m => m.UserId == userId) is { } member)
        {
            member.Role = role;
        }
        else
        {
            db.GymMembers.Add(new GymMember { GymId = gym.Id, UserId = userId, Role = role });
        }
    }

    private static void Log(BlocwerkDbContext db, Gym gym, Guid actorId, GymLogType type, Guid? subject, string? details) =>
        db.GymLog.Add(new GymLogEntry { GymId = gym.Id, ActorId = actorId, Type = type, SubjectUserId = subject, Details = details });

    private static async Task EnsureLiveAsync(BlocwerkDbContext db, Guid userId, CancellationToken ct)
    {
        if (GhostUser.Is(userId) || !await db.Users.IgnoreQueryFilters().AnyAsync(u => u.Id == userId && u.DeletedAt == null && u.SuspendedAt == null, ct))
        {
            throw new InvalidOperationException(MemberNotFoundMessage);
        }
    }

    // Nobody is named a maintainer without being asked who hides from the caller: an account on the hidden list, one
    // that blocked the caller, one the caller blocked. The same answer as for no account, so the route is no way to
    // find out which. (An invitation the person accepts comes with the web pages.)
    private static async Task EnsureReachableAsync(BlocwerkDbContext db, Guid callerId, Guid userId, CancellationToken ct)
    {
        if (userId != callerId
            && (db.IsListedAsHidden(userId)
                || await db.UserBlocks.IgnoreQueryFilters().AnyAsync(
                    b => (b.BlockerId == callerId && b.BlockedId == userId) || (b.BlockerId == userId && b.BlockedId == callerId), ct)))
        {
            throw new InvalidOperationException(MemberNotFoundMessage);
        }
    }

    private async Task<(BlocwerkDbContext Db, Gym Gym, Guid AdminId)> AsAppAdminAsync(Guid gymId, string action, CancellationToken ct)
    {
        var (db, user) = await OpenAsync(action, ct);
        try
        {
            await AppAdminGuard.EnsureAppAdminAsync(db, user.Id, ct);
            return (db, await GymForAsync(db, gymId, user.Id, adminsOnly: true, ct), user.Id);
        }
        catch
        {
            await db.DisposeAsync();
            throw;
        }
    }
}
