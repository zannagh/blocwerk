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
    public async Task<string> RotateJoinTokenAsync(Guid wallId)
    {
        using var op = BlocwerkMetrics.TimeOperation("Wall.RotateJoinToken", wallId);
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = user.Id;

            // A share link is the one thing a wall admin can mint that OUTLIVES the kiosk session:
            // it is redeemed later, from any browser, by anyone who read it off the tablet, and it
            // inserts a permanent WallMember that survives the 30-minute window, the PIN and
            // revoking the kiosk key. So it is refused for every kiosk session — including one
            // acting as a genuine admin of this very wall, which is why the wall guard below is not
            // enough on its own.
            KioskGuard.EnsureNotKiosk(_kioskContext, db, "Generating a share link");

            // Owner-aware admin check: a bare-owner (no explicit Admin member row) counts as admin,
            // matching the client _isAdmin gate. Everyone else is rejected exactly as before.
            await WallAdminGuard.EnsureWallAdminAsync(db, wallId, user.Id, CancellationToken.None);
            await Access.DemoWallGuard.EnsureNotDemoAsync(db, wallId, CancellationToken.None);

            var wall = await db.Walls
                           .Include(w => w.Members)
                           .FirstOrDefaultAsync(w => w.Id == wallId);
            if (wall == null)
            {
                _logger.LogWarning("Wall {WallId} not found for share token generation by {UserId}", wallId, user.Id);
                throw new InvalidOperationException("Wall not found");
            }

            // Only the invite: the public share link (ShareToken) stays, so pages already handed around keep working.
            wall.JoinToken = WallTokens.Create();
            wall.ShareToken ??= WallTokens.Create();
            await db.SaveChangesAsync();
            _logger.LogInformation("Invite token replaced for wall {WallId} by {UserId}", wallId, user.Id);
            return wall.JoinToken;
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    public async Task<string> GetOrCreateJoinTokenAsync(Guid wallId)
    {
        using var op = BlocwerkMetrics.TimeOperation("Wall.GetOrCreateJoinToken", wallId);
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = user.Id;

            // A share link outlives any session, so kiosks never mint one — same reasoning as
            // GenerateShareTokenAsync. Below this, the member gate is enough: unlike regeneration,
            // handing out the existing link is something any member of the wall may do.
            KioskGuard.EnsureNotKiosk(_kioskContext, db, "Sharing an invite link");

            // IgnoreQueryFilters so a bare-owner (no member row) can still be found: the Wall filter
            // gates on membership only, not ownership, so a filtered read would hide a legacy owner's
            // own wall. Authorization is enforced explicitly just below, matching the owner branches of
            // WallAdminGuard.
            var wall = await db.Walls.IgnoreQueryFilters().FirstOrDefaultAsync(w => w.Id == wallId);
            if (wall == null)
            {
                _logger.LogWarning("Wall {WallId} not found for share token lookup by {UserId}", wallId, user.Id);
                throw new InvalidOperationException("Wall not found");
            }

            SectionGuard.EnsureNotSection(wall);

            // Member gate with an owner fallback: any WallMember may share the link, but so may the
            // wall owner even on a legacy wall where they have no explicit member row (mirrors the
            // owner-aware admin check in GenerateShareTokenAsync — an owner is never denied their own
            // wall's existing link). A maintainer of the wall's gym runs the wall without a member row.
            var isMember = await db.WallMembers.AnyAsync(m => m.WallId == wallId && m.UserId == user.Id)
                || await Access.GymWallAccess.RoleAsync(db, wallId, user.Id) is not null;
            if (!isMember && wall.OwnerId != user.Id)
            {
                throw new UnauthorizedAccessException($"User {user.Id} is not a member of wall {wallId}.");
            }

            // A guest must not hand the invite on: whoever opens it joins as a full member.
            await Access.GuestAccess.EnsureNotGuestAsync(db, wallId, user.Id);
            await Access.DemoWallGuard.EnsureNotDemoAsync(db, wallId, CancellationToken.None);

            // Non-destructive: reuse an existing link so members do not silently invalidate one
            // another's invites. Only mint (and save) when the wall has never had a token. The public share token is
            // minted alongside, because an invite opened while signed out shows the wall through it (Join page).
            if (!string.IsNullOrEmpty(wall.JoinToken) && !string.IsNullOrEmpty(wall.ShareToken))
            {
                return wall.JoinToken;
            }

            wall.JoinToken ??= WallTokens.Create();
            wall.ShareToken ??= WallTokens.Create();
            await db.SaveChangesAsync();
            _logger.LogInformation("Invite token minted for wall {WallId} by member {UserId}", wallId, user.Id);
            return wall.JoinToken;
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }

    public async Task<Wall?> GetWallByJoinTokenAsync(string joinToken)
    {
        await using var db = await _dbContextFactory.CreateDbContextAsync();
        db.CurrentUserId = Guid.Empty;

        // The token is the authority, as in JoinWallAsync; only the slim row, for the signed-out Join page.
        return await db.Walls.IgnoreQueryFilters().AsNoTracking()
            .Where(w => w.JoinToken != null && w.JoinToken == joinToken && !w.IsDemo)
            .WithoutPhotos()
            .FirstOrDefaultAsync();
    }

    public async Task<Wall> JoinWallAsync(string joinToken)
    {
        using var op = BlocwerkMetrics.TimeOperation("Wall.Join");
        try
        {
            var user = await _currentUserService.GetCurrentUserAsync();
            await using var db = await _dbContextFactory.CreateDbContextAsync();
            db.CurrentUserId = Guid.Empty;

            // The redeeming half of the same escalation: joining writes a permanent WallMember for
            // the acting user, and this query deliberately runs with the membership gate disabled so
            // a token alone is enough. From a public tablet that is somebody else's account being
            // enrolled into a wall they never chose.
            KioskGuard.EnsureNotKiosk(_kioskContext, db, "Joining a wall from a share link");

            // The demo wall has no members by design (DemoWallGuard): its token, if one was ever made, joins nobody.
            var wall = await db.Walls.FirstOrDefaultAsync(w => w.JoinToken != null && w.JoinToken == joinToken && !w.IsDemo);
            if (wall == null)
            {
                _logger.LogWarning("Invalid invite token used to join by {UserId}", user.Id);
                throw new UserFacingException("This invite link is not valid any more.");
            }

            if (await NewMembers.AddAsync(db, wall.Id, user.Id) is not null)
            {
                await db.SaveChangesAsync();
                BlocwerkMetrics.RecordMemberJoined(wall.Id);
                await _activityLogService.LogAsync(wall.Id, null, ActivityType.MemberJoined);
                _logger.LogInformation("User {UserId} joined wall {WallId}", user.Id, wall.Id);

                // Only on the path that actually inserted a new membership (the already-a-member case
                // skips this block). Guarded internally, so it never breaks or blocks the join.
                if (_pushNotificationService is not null)
                {
                    await _pushNotificationService.NotifyMemberJoinedAsync(wall.Id, user.Id);
                }
            }

            return wall;
        }
        catch (Exception ex)
        {
            op.Fail(ex);
            throw;
        }
    }
}
