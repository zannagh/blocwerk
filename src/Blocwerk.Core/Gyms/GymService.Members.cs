// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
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
    public const string OwnerMessage = "The gym's maintainer stays an admin. Hand the gym over first.";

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
            .Select(m => new { m.UserId, m.User.DisplayName, m.User.CustomDisplayName, m.Role, m.CreatedAt })
            .ToListAsync(ct);
        return rows
            .Select(m => new GymMemberView(
                m.UserId,
                !named && m.UserId != user.Id && db.IsListedAsHidden(m.UserId)
                    ? PlaceholderIdentity.DisplayName
                    : string.IsNullOrWhiteSpace(m.CustomDisplayName) ? m.DisplayName : m.CustomDisplayName,
                m.Role,
                m.UserId == gym.OwnerId,
                m.CreatedAt))
            .ToList();
    }

    /// <inheritdoc />
    public async Task SetMemberAsync(Guid gymId, Guid userId, GymRole role, CancellationToken ct = default)
    {
        var (db, user) = await OpenAsync("Changing who runs a gym", ct);
        await using var held = db;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await GymRoleLock.TakeAsync(db, [gymId], ct);
        var gym = await GymForAsync(db, gymId, user.Id, adminsOnly: true, ct);
        if (userId == gym.OwnerId || !Enum.IsDefined(role))
        {
            throw new UserFacingException(userId == gym.OwnerId ? OwnerMessage : "role must be Admin or Moderator.");
        }

        // Only somebody who said yes to a role before: whoever is new accepts an invitation first.
        var member = gym.Members.FirstOrDefault(m => m.UserId == userId) ?? throw new InvalidOperationException(MemberNotFoundMessage);
        member.Role = role;
        Log(db, gym, user.Id, GymLogType.MemberSet, userId, role.ToString());
        await db.SaveChangesAsync(ct);
        await Runners.GymRunnerLinks.DropOrphanedAsync(db, gymId, ct);
        await transaction.CommitAsync(ct);
    }

    /// <inheritdoc />
    public async Task RemoveMemberAsync(Guid gymId, Guid userId, CancellationToken ct = default)
    {
        var (db, user) = await OpenAsync("Changing who runs a gym", ct);
        await using var held = db;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await GymRoleLock.TakeAsync(db, [gymId], ct);
        var gym = await GymForAsync(db, gymId, user.Id, adminsOnly: userId == user.Id ? false : true, ct);
        if (userId == gym.OwnerId)
        {
            throw new UserFacingException(OwnerMessage);
        }

        var member = gym.Members.FirstOrDefault(m => m.UserId == userId) ?? throw new InvalidOperationException(MemberNotFoundMessage);
        db.GymMembers.Remove(member);
        Log(db, gym, user.Id, GymLogType.MemberRemoved, userId, null);
        await db.SaveChangesAsync(ct);
        await Runners.GymRunnerLinks.DropOrphanedAsync(db, gymId, ct);
        await HiddenGymHomes.ClearAsync(db, gymId, logger, ct);

        // Their open streams on the gym's walls decide again now, not at the next periodic check.
        await GymWallRevocation.MemberRemovedAsync(db, await GymWallRevocation.WallsAsync(db, gymId, ct), userId, member.Role, logger);
        await transaction.CommitAsync(ct);
    }

    /// <inheritdoc />
    public async Task<GymHandOverOutcome> HandOverAsync(Guid gymId, Guid newOwnerId, bool alone = false, CancellationToken ct = default, bool demoteOthers = false)
    {
        var (db, _, admin) = await AsAppAdminAsync(gymId, "Handing a gym over", ct);
        await using var held = db;
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        await GymRoleLock.TakeAsync(db, [gymId], ct);
        db.ChangeTracker.Clear();
        var gym = await GymForAsync(db, gymId, admin, adminsOnly: true, ct);
        await EnsureLiveAsync(db, newOwnerId, ct);
        var former = gym.OwnerId;
        if (former != newOwnerId)
        {
            await MakeOwnerAsync(db, gym, newOwnerId, admin, ct);
        }

        var lost = alone ? await RemoveOthersAsync(db, gym, admin, ct) : [];
        IReadOnlyList<Guid> demoted = [];
        if (demoteOthers && !alone)
        {
            demoted = await DemoteOtherAdminsAsync(db, gym, admin, ct);
        }

        await transaction.CommitAsync(ct);
        logger.LogWarning(
            "Gym {GymId} handed over from {FormerOwnerId} to {OwnerId} by {AdminId}; {Lost} others lost their role",
            gymId,
            former,
            newOwnerId,
            admin,
            lost.Count);
        return new GymHandOverOutcome(former != newOwnerId, lost, demoted);
    }

    private static async Task MakeOwnerAsync(BlocwerkDbContext db, Gym gym, Guid newOwnerId, Guid admin, CancellationToken ct)
    {
        var former = gym.OwnerId;
        (gym.OwnerId, gym.UpdatedAt) = (newOwnerId, DateTimeOffset.UtcNow);
        Grant(db, gym, newOwnerId, GymRole.Admin);
        await GymBarAccounts.LiftForRoleAsync(db, gym.Id, newOwnerId, admin, ct);
        Log(db, gym, admin, GymLogType.HandedOver, newOwnerId, $"from {former}");
        await db.SaveChangesAsync(ct);
        await GymSectionOwner.FollowAsync(db, gym.Id, newOwnerId, ct);
    }

    // The other admins stay in the gym, as moderators; each change has its entry.
    private static async Task<IReadOnlyList<Guid>> DemoteOtherAdminsAsync(BlocwerkDbContext db, Gym gym, Guid admin, CancellationToken ct)
    {
        var others = await db.GymMembers.IgnoreQueryFilters().Where(m => m.GymId == gym.Id && m.UserId != gym.OwnerId && m.Role == GymRole.Admin).ToListAsync(ct);
        foreach (var member in others)
        {
            member.Role = GymRole.Moderator;
            Log(db, gym, admin, GymLogType.MemberSet, member.UserId, "Moderator, the gym was handed over");
        }

        await db.SaveChangesAsync(ct);
        await Runners.GymRunnerLinks.DropOrphanedAsync(db, gym.Id, ct);
        return others.ConvertAll(m => m.UserId);
    }

    // Everybody but the owner loses their role, and the links that would give one stop working. Each entry keeps the role,
    // so it can be given again.
    private async Task<IReadOnlyList<Guid>> RemoveOthersAsync(BlocwerkDbContext db, Gym gym, Guid admin, CancellationToken ct)
    {
        // Past the hidden-accounts filter: somebody hidden must not keep a role that nobody sees.
        var others = await db.GymMembers.IgnoreQueryFilters().Where(m => m.GymId == gym.Id && m.UserId != gym.OwnerId).ToListAsync(ct);
        db.GymMembers.RemoveRange(others);
        foreach (var member in others)
        {
            Log(db, gym, admin, GymLogType.MemberRemoved, member.UserId, member.Role.ToString());
        }

        await db.SaveChangesAsync(ct);
        await Runners.GymRunnerLinks.DropOrphanedAsync(db, gym.Id, ct);
        await HiddenGymHomes.ClearAsync(db, gym.Id, logger, ct);
        await db.GymInvitations.IgnoreQueryFilters().Where(i => i.GymId == gym.Id).ExecuteDeleteAsync(ct);

        // Their open streams on the gym's walls decide again now, as when one person is removed.
        var walls = await GymWallRevocation.WallsAsync(db, gym.Id, ct);
        foreach (var member in others)
        {
            await GymWallRevocation.MemberRemovedAsync(db, walls, member.UserId, member.Role, logger);
        }

        return others.ConvertAll(m => m.UserId);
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
            if (hidden)
            {
                await GymWallRevocation.RecordAsync(db, gymId, ct);
            }
            else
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
        if (await db.Walls.IgnoreQueryFilters().AnyAsync(w => w.GymId == gymId && w.Kind == WallKind.Section, ct))
        {
            throw new UserFacingException(HasSectionsMessage);
        }

        if (!gym.IsHidden)
        {
            await GymWallRevocation.RecordAsync(db, gymId, ct);
        }

        // Its walls stay, as home walls of their owners: the database clears their GymId.
        Log(db, gym, admin, GymLogType.Deleted, null, gym.Name);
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
        await HiddenGymHomes.ClearAsync(db, gymId, logger, ct);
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
