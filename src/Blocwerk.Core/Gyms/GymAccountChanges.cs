// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Helpers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Gyms;

/// <summary>What happens to a person's gyms and gym roles when their account is erased or merged into another.</summary>
internal static class GymAccountChanges
{
    /// <summary>
    /// The erased person's roles go. A gym they own passes to its longest-standing other admin who can act. With none it stays with
    /// the erased account (nobody can act as it) and is hidden: its name and address were theirs to give, so they leave
    /// the list and the search, and its walls are no longer public through it, until an app admin hands it over or shows
    /// it again.
    /// </summary>
    /// <param name="db">The erasure's context, inside its transaction.</param>
    /// <param name="userId">The erased account.</param>
    /// <param name="logger">Logs a failed feed append.</param>
    /// <param name="ct">Cancellation.</param>
    public static async Task EraseAsync(BlocwerkDbContext db, Guid userId, ILogger logger, CancellationToken ct)
    {
        var closed = new List<(Guid Id, int Generation)>();
        var hidden = new List<Guid>();
        await GymRoleLock.TakeAsync(
            db,
            await db.Gyms.Where(g => g.OwnerId == userId || g.Members.Any(m => m.UserId == userId)).Select(g => g.Id).ToListAsync(ct),
            ct);
        foreach (var gym in await db.Gyms.Where(g => g.OwnerId == userId).ToListAsync(ct))
        {
            // With no heir the gym's sections stay with the erased account, as the gym does.
            var heir = await db.GymMembers.IgnoreQueryFilters()
                .Where(m => m.GymId == gym.Id && m.UserId != userId && m.Role == GymRole.Admin && m.User.DeletedAt == null && m.User.SuspendedAt == null)
                .OrderBy(m => m.CreatedAt).Select(m => (Guid?)m.UserId).FirstOrDefaultAsync(ct);
            gym.OwnerId = heir ?? userId;
            await GymSectionOwner.FollowAsync(db, gym.Id, gym.OwnerId, ct);
            if (heir is null && !gym.IsHidden)
            {
                gym.IsHidden = true;
                hidden.Add(gym.Id);
                db.GymLog.Add(new GymLogEntry { GymId = gym.Id, ActorId = GhostUser.Id, Type = GymLogType.Hidden, Details = "owner erased" });
                await GymWallRevocation.RecordAsync(db, gym.Id, ct);
                closed.AddRange(await GymWallRevocation.WallsAsync(db, gym.Id, ct));
            }
        }

        // What they asked for goes with them, and their name from what they decided.
        foreach (var request in await db.GymRequests.IgnoreQueryFilters().Where(r => r.UserId == userId || r.DecidedByUserId == userId).ToListAsync(ct))
        {
            request.DecidedByUserId = request.DecidedByUserId == userId ? null : request.DecidedByUserId;
            if (request.UserId == userId)
            {
                db.GymRequests.Remove(request);
            }
        }

        // Their claims on gyms go with them (the reason is about themselves), and their name from what they decided.
        foreach (var claim in await db.GymClaims.IgnoreQueryFilters().Where(c => c.UserId == userId || c.DecidedByUserId == userId).ToListAsync(ct))
        {
            claim.DecidedByUserId = claim.DecidedByUserId == userId ? null : claim.DecidedByUserId;
            if (claim.UserId == userId)
            {
                db.GymClaims.Remove(claim);
            }
        }

        await db.Gyms.IgnoreQueryFilters().Where(g => g.RemovedByUserId == userId)
            .ExecuteUpdateAsync(s => s.SetProperty(g => g.RemovedByUserId, (Guid?)null), ct);
        await Allowances.WallRequestAccounts.EraseAsync(db, userId, ct);
        await GymBarAccounts.EraseAsync(db, userId, ct);
        await db.SectionResetPlans.Where(x => x.SetById == userId).ExecuteUpdateAsync(s => s.SetProperty(x => x.SetById, (Guid?)null), ct);
        await GymMapAccounts.EraseAsync(db, userId, ct);
        db.GymMembers.RemoveRange(await db.GymMembers.IgnoreQueryFilters().Where(m => m.UserId == userId).ToListAsync(ct));
        db.GymInvitations.RemoveRange(await db.GymInvitations.IgnoreQueryFilters().Where(i => i.InvitedById == userId).ToListAsync(ct));
        await db.SaveChangesAsync(ct);
        foreach (var gymId in hidden)
        {
            await HiddenGymHomes.ClearAsync(db, gymId, logger, ct);
        }

        if (db.Database.CurrentTransaction is not null)
        {
            await GymWallRevocation.ClosedAsync(db, closed, logger, ct);
        }
    }

    /// <summary>
    /// The source's gyms and roles become the target's; where both hold a role in a gym the higher one stays. A gym the
    /// source owned always has the target as its owner and admin afterwards, so a merge leaves no gym without one.
    /// </summary>
    public static async Task MergeAsync(BlocwerkDbContext db, Guid sourceUserId, Guid targetUserId)
    {
        await GymRoleLock.TakeAsync(
            db,
            await db.Gyms
                .Where(g => g.OwnerId == sourceUserId || g.Members.Any(m => m.UserId == sourceUserId || m.UserId == targetUserId))
                .Select(g => g.Id).ToListAsync());
        await db.GymLog.Where(e => e.ActorId == sourceUserId).ExecuteUpdateAsync(s => s.SetProperty(e => e.ActorId, targetUserId));
        await db.GymLog.Where(e => e.SubjectUserId == sourceUserId).ExecuteUpdateAsync(s => s.SetProperty(e => e.SubjectUserId, targetUserId));
        await db.SectionResetPlans.Where(x => x.SetById == sourceUserId).ExecuteUpdateAsync(s => s.SetProperty(x => x.SetById, targetUserId));
        var rows = await db.GymMembers.IgnoreQueryFilters().Where(m => m.UserId == sourceUserId || m.UserId == targetUserId).ToListAsync();
        foreach (var source in rows.Where(m => m.UserId == sourceUserId))
        {
            if (rows.FirstOrDefault(m => m.UserId == targetUserId && m.GymId == source.GymId) is { } target)
            {
                target.Role = source.Role == GymRole.Admin ? GymRole.Admin : target.Role;
            }
            else
            {
                db.GymMembers.Add(new GymMember { GymId = source.GymId, UserId = targetUserId, Role = source.Role, CreatedAt = source.CreatedAt });
            }

            db.GymMembers.Remove(source);
        }

        await db.Gyms.IgnoreQueryFilters().Where(g => g.RemovedByUserId == sourceUserId)
            .ExecuteUpdateAsync(s => s.SetProperty(g => g.RemovedByUserId, targetUserId));
        await Allowances.WallRequestAccounts.MergeAsync(db, sourceUserId, targetUserId);
        await GymBarAccounts.MergeAsync(db, sourceUserId, targetUserId);
        await GymMapAccounts.MergeAsync(db, sourceUserId, targetUserId);
        foreach (var invitation in await db.GymInvitations.IgnoreQueryFilters().Where(i => i.InvitedById == sourceUserId).ToListAsync())
        {
            invitation.InvitedById = targetUserId;
        }

        foreach (var request in await db.GymRequests.IgnoreQueryFilters().Where(r => r.UserId == sourceUserId || r.DecidedByUserId == sourceUserId).ToListAsync())
        {
            request.UserId = request.UserId == sourceUserId ? targetUserId : request.UserId;
            request.DecidedByUserId = request.DecidedByUserId == sourceUserId ? targetUserId : request.DecidedByUserId;
        }

        // Two waiting claims on one gym (one each) become one: the target's stays.
        var waitingOn = await db.GymClaims.IgnoreQueryFilters().Where(c => c.UserId == targetUserId && c.Status == GymRequestStatus.Pending).Select(c => c.GymId).ToListAsync();
        foreach (var claim in await db.GymClaims.IgnoreQueryFilters().Where(c => c.UserId == sourceUserId || c.DecidedByUserId == sourceUserId).ToListAsync())
        {
            if (claim.UserId == sourceUserId && claim.Status == GymRequestStatus.Pending && waitingOn.Contains(claim.GymId))
            {
                db.GymClaims.Remove(claim);
                continue;
            }

            claim.UserId = claim.UserId == sourceUserId ? targetUserId : claim.UserId;
            claim.DecidedByUserId = claim.DecidedByUserId == sourceUserId ? targetUserId : claim.DecidedByUserId;
        }

        foreach (var gym in await db.Gyms.Where(g => g.OwnerId == sourceUserId).ToListAsync())
        {
            gym.OwnerId = targetUserId;

            // The walls moved before the gym's lock was taken: a section added in between still has the source as its owner.
            await GymSectionOwner.FollowAsync(db, gym.Id, targetUserId);

            // The owner is always an admin: also where the source's own row was missing or the target's was a moderator's.
            if (db.GymMembers.Local.FirstOrDefault(m => m.GymId == gym.Id && m.UserId == targetUserId && db.Entry(m).State != EntityState.Deleted) is { } row)
            {
                row.Role = GymRole.Admin;
            }
            else
            {
                db.GymMembers.Add(new GymMember { GymId = gym.Id, UserId = targetUserId, Role = GymRole.Admin });
            }
        }

        GymBarAccounts.LiftWhereRoles(db, targetUserId);
    }
}
