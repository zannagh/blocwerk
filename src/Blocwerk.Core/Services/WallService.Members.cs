// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Telemetry;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Services;

public partial class WallService
{
    public async Task<List<WallMember>> GetMemberListAsync(Guid wallId)
    {
        var members = await GetMembersAsync(wallId);
        var user = await _currentUserService.GetCurrentUserAsync();
        await using var db = await _dbContextFactory.CreateDbContextAsync();
        db.CurrentUserId = user.Id;
        if (db.HiddenAccountIds.Length == 0 || !await WallAdminGuard.IsWallAdminAsync(db, wallId, user.Id, CancellationToken.None))
        {
            return members;
        }

        var all = await db.WallMembers.AsNoTracking()
            .Include(m => m.User)
            .Where(m => m.WallId == wallId)
            .OrderBy(m => m.JoinedAt)
            .ToListAsync();
        foreach (var member in all)
        {
            member.IsHidden = db.IsListedAsHidden(member.UserId);
        }

        return all;
    }

    public async Task<List<WallMember>> GetMembersAsync(Guid wallId)
    {
        using var op = BlocwerkMetrics.TimeOperation("Wall.GetMembers", wallId);
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = user.Id;

            // WallMember carries no query filter of its own, so the wall id alone used to hand ANY signed-in
            // caller any wall's member list. Reaching through to db.Walls puts it under the membership filter (and the
            // kiosk wall gate); anyone else gets an empty list.
            return await db.WithoutHidden(db.WallMembers)
                .AsNoTracking()
                .Include(wm => wm.User)
                .Where(wm => wm.WallId == wallId && db.Walls.Any(w => w.Id == wallId))
                .OrderBy(wm => wm.JoinedAt)
                .ToListAsync();
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    public async Task<bool> IsMemberAsync(Guid wallId)
    {
        using var op = BlocwerkMetrics.TimeOperation("Wall.IsMember", wallId);
        try
        {
            User user;
            try
            {
                user = await _currentUserService.GetCurrentUserAsync();
            }
            catch (UnauthorizedAccessException)
            {
                return false;
            }

            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = user.Id;
            return await db.Walls.AnyAsync(w => w.Id == wallId)
                   && !await Access.GuestAccess.IsGuestAsync(db, wallId, user.Id);
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    public async Task<bool> UsersShareAWallAsync(Guid userA, Guid userB)
    {
        using var op = BlocwerkMetrics.TimeOperation("Wall.UsersShareAWall");
        try
        {
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = Guid.Empty;

            // userA is the one looking: a hidden userB shares a wall with nobody but themselves.
            if (userA != userB && db.IsListedAsHidden(userB))
            {
                return false;
            }

            var wallsOfA = db.WallMembers.Where(m => m.UserId == userA).Select(m => m.WallId);
            return await db.WallMembers.AnyAsync(m => m.UserId == userB && wallsOfA.Contains(m.WallId))
                || await GymWallAccess.ShareAWallAsync(db, userA, userB);
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    public async Task SetMemberRoleAsync(Guid wallId, Guid userId, WallRole role)
    {
        using var op = BlocwerkMetrics.TimeOperation("Wall.SetMemberRole", wallId);
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = user.Id;

            var wall = await db.Walls
                           .Include(w => w.Members)
                           .FirstOrDefaultAsync(w => w.Id == wallId);
            if (wall == null)
            {
                _logger.LogWarning("Wall {WallId} not found for member role change by {UserId}", wallId, user.Id);
                throw new InvalidOperationException("Wall not found");
            }

            // Owner-aware admin check: a bare-owner (no explicit Admin member row) counts as admin,
            // matching the client _isAdmin gate. Everyone else is rejected exactly as before.
            await WallAdminGuard.EnsureWallAdminAsync(db, wallId, user.Id, CancellationToken.None);

            // The owner is the wall's admin by ownership; a role row of theirs must never demote them.
            if (userId == wall.OwnerId)
            {
                throw new InvalidOperationException(OwnerRoleMessage);
            }

            // Nor may an admin take their own admin role away: only another admin could give it back.
            if (userId == user.Id && role != WallRole.Admin)
            {
                throw new InvalidOperationException(SelfRoleMessage);
            }

            var membership = await db.WallMembers
                .FirstOrDefaultAsync(wm => wm.WallId == wallId && wm.UserId == userId);
            if (membership == null)
            {
                _logger.LogWarning("Member {TargetUserId} not found on wall {WallId} for role change by {UserId}", userId, wallId, user.Id);
                throw new InvalidOperationException("Member not found");
            }

            var becomesGuest = role == WallRole.Guest && membership.Role != WallRole.Guest;
            membership.Role = role;
            if (becomesGuest)
            {
                await Access.GuestDemotion.ApplyAsync(db, wall, membership);
            }

            await db.SaveChangesAsync();

            await _activityLogService.LogAsync(wallId, null, ActivityType.MemberRoleChanged, $"Role changed to {role}");
            _logger.LogInformation("Member {TargetUserId} on wall {WallId} role changed to {Role} by {UserId}", userId, wallId, role, user.Id);
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }
}
