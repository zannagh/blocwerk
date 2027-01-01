// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Blocwerk.Core.Telemetry;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Public.AccessRequests;

/// <content>The admin side: the queue and the decisions.</content>
public sealed partial class WallAccessRequestService
{
    /// <summary>The refusal for a request that is gone or decided already.</summary>
    public const string AlreadyDecided = "This request was decided already.";

    /// <inheritdoc />
    public async Task<IReadOnlyList<AccessRequestItem>> PendingAsync(Guid wallId, CancellationToken ct = default)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        await AdminAsync(db, wallId, ct);
        var rows = await db.WallAccessRequests.AsNoTracking()
            .Where(r => r.WallId == wallId && r.Status == AccessRequestStatus.Pending)
            .OrderBy(r => r.CreatedAt)
            .Select(r => new QueuedRequest(
                r.Id,
                r.UserId,
                r.ShownName,
                r.Note,
                r.CreatedAt,
                r.User.CreatedAt,
                r.User.DisplayName,
                r.User.CustomDisplayName,
                r.ShowsAccount,
                r.User.Email,
                r.User.EmailVerified))
            .ToListAsync(ct);

        var sharing = await PublicSharingConsent.SharingAsync(db, rows.Select(r => r.UserId).ToArray(), ct);
        var now = clock.GetUtcNow();
        return rows.Select(r => Item(r, sharing.Contains(r.UserId), now)).ToList();
    }

    // Who was told sees their account shown. For anybody else the account's own name only where it shares its info on
    // public walls; otherwise what they typed.
    private static AccessRequestItem Item(QueuedRequest r, bool shares, DateTimeOffset now)
    {
        var named = r.Told || shares;
        var name = named ? Named(r.CustomDisplayName, r.DisplayName) : r.ShownName ?? AccessRequestRules.PrivateName;
        var email = r.Told && !string.IsNullOrWhiteSpace(r.Email) ? r.Email : null;
        return new AccessRequestItem(r.Id, name, !named && r.ShownName is not null, AgeDays(now, r.AccountCreated), r.Note, r.CreatedAt)
        {
            Email = email,
            EmailConfirmed = email is not null && r.EmailVerified,
        };
    }

    /// <inheritdoc />
    public async Task DecideAsync(Guid wallId, Guid requestId, AccessRequestAction action, CancellationToken ct = default)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        var admin = await AdminAsync(db, wallId, ct);
        db.CurrentUserId = admin.Id;
        var approving = action is AccessRequestAction.Approve or AccessRequestAction.ApproveAsGuest;
        var requesterId = await PendingRequesterAsync(db, wallId, requestId, approving, ct);
        var status = StatusOf(action);

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var member = approving ? await NewMembers.AddAsync(db, wallId, requesterId, action == AccessRequestAction.ApproveAsGuest) : null;
        var granted = member?.Role;
        var now = clock.GetUtcNow();

        // The row is single-use: only a pending one is claimed, so two admins deciding at once cannot both win.
        var claimed = await db.WallAccessRequests
            .Where(r => r.Id == requestId && r.WallId == wallId && r.Status == AccessRequestStatus.Pending)
            .ExecuteUpdateAsync(
                s => s.SetProperty(r => r.Status, status)
                    .SetProperty(r => r.DecidedAt, now)
                    .SetProperty(r => r.DecidedByUserId, admin.Id)
                    .SetProperty(r => r.Note, (string?)null)
                    .SetProperty(r => r.ShownName, (string?)null)
                    .SetProperty(r => r.GrantedRole, granted),
                ct);
        if (claimed == 0)
        {
            throw new UserFacingException(AlreadyDecided);
        }

        if (member is not null)
        {
            db.ActivityLog.Add(new ActivityLogEntry { WallId = wallId, UserId = requesterId, Type = ActivityType.MemberJoined, Timestamp = now });
            try
            {
                await db.SaveChangesAsync(ct);
            }
            catch (DbUpdateException)
            {
                // The person joined by an invite link between the check and the save; nothing was decided.
                throw new UserFacingException("This person is a member already.");
            }
        }

        await transaction.CommitAsync(ct);
        logger.LogInformation("Request {RequestId} on wall {WallId}: {Action} by admin {AdminId}", requestId, wallId, action, admin.Id);
        await AnnounceJoinAsync(member, wallId, requesterId);
    }

    private static int AgeDays(DateTimeOffset now, DateTimeOffset created) => Math.Max(0, (int)(now - created).TotalDays);

    private static string Named(string? custom, string display) => string.IsNullOrWhiteSpace(custom) ? display : custom;

    private static AccessRequestStatus StatusOf(AccessRequestAction action) => action switch
    {
        AccessRequestAction.Approve or AccessRequestAction.ApproveAsGuest => AccessRequestStatus.Approved,
        AccessRequestAction.Decline => AccessRequestStatus.Declined,
        AccessRequestAction.DeclineAndBlock => AccessRequestStatus.Blocked,
        _ => throw new ArgumentOutOfRangeException(nameof(action)),
    };

    // The requester of a pending request on this wall. An approval needs a live account: a deleted or suspended one cannot join.
    private static async Task<Guid> PendingRequesterAsync(BlocwerkDbContext db, Guid wallId, Guid requestId, bool approving, CancellationToken ct)
    {
        var row = await db.WallAccessRequests.AsNoTracking()
            .Where(r => r.Id == requestId && r.WallId == wallId && r.Status == AccessRequestStatus.Pending)
            .Select(r => new { r.UserId, Live = r.User.DeletedAt == null && r.User.SuspendedAt == null })
            .FirstOrDefaultAsync(ct) ?? throw new UserFacingException(AlreadyDecided);
        return approving && !row.Live ? throw new UserFacingException("This person's account is not active any more.") : row.UserId;
    }

    // The caller as the wall's owner or admin. A person who is on no part of the wall learns nothing of it (the same answer as
    // a wall that is not there); a member who is no admin is refused as such.
    private async Task<User> AdminAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct)
    {
        if (!publicWalls.Enabled)
        {
            throw new AccessRequestsUnavailableException();
        }

        KioskGuard.EnsureNotKiosk(kiosk, db, "Deciding who joins a wall");
        var user = await currentUser.GetCurrentUserAsync();
        var ownerId = await db.Walls.IgnoreQueryFilters().AsNoTracking().Where(w => w.Id == wallId && !w.IsDemo)
            .Select(w => (Guid?)w.OwnerId).FirstOrDefaultAsync(ct) ?? throw new AccessRequestsUnavailableException();
        var role = await db.WallMembers.IgnoreQueryFilters().Where(m => m.WallId == wallId && m.UserId == user.Id)
            .Select(m => (WallRole?)m.Role).FirstOrDefaultAsync(ct);

        // An admin of the wall's gym decides as the wall's own admins do; a moderator of it is a member who does not.
        role = Access.GymWallAccess.Effective(role, await Access.GymWallAccess.RoleAsync(db, wallId, user.Id, ct));
        if (ownerId != user.Id && role is null)
        {
            throw new AccessRequestsUnavailableException();
        }

        return ownerId == user.Id || role == WallRole.Admin
            ? user
            : throw new UnauthorizedAccessException("Only the wall's admins decide who joins.");
    }

    // After the commit, as the invite link does it: the activity entry is in the transaction, the count and the notice are not.
    private async Task AnnounceJoinAsync(WallMember? member, Guid wallId, Guid requesterId)
    {
        if (member is null)
        {
            return;
        }

        BlocwerkMetrics.RecordMemberJoined(wallId);
        if (push is not null)
        {
            await push.NotifyMemberJoinedAsync(wallId, requesterId);
        }
    }
}
