// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Public.AccessRequests;

/// <inheritdoc cref="IWallAccessRequestService"/>
/// <remarks>
/// The requester side. Only a signed-in person asks, never from a kiosk tablet, and only a wall that is public now (switch on,
/// flagged, not in update mode, not the demo). The caps are held here and, for "one open request", by a unique index too.
/// </remarks>
public sealed partial class WallAccessRequestService(
    IDbContextFactory<BlocwerkDbContext> contexts,
    ICurrentUserService currentUser,
    PublicWallsSwitch publicWalls,
    IPushNotificationService? push,
    ILogger<WallAccessRequestService> logger,
    IKioskContext? kiosk = null,
    TimeProvider? clock = null) : IWallAccessRequestService
{
    private readonly TimeProvider clock = clock ?? TimeProvider.System;

    /// <inheritdoc />
    public async Task<AccessRequestState> MyStateAsync(Guid wallId, CancellationToken ct = default)
    {
        var user = await RequesterAsync();
        await using var db = await contexts.CreateDbContextAsync(ct);
        await PublicWallAsync(db, wallId, ct);
        var standing = await StandingAsync(db, wallId, user.Id, ct);
        return new AccessRequestState(standing) { Account = await AccountAsync(db, user.Id, ct) };
    }

    /// <inheritdoc />
    public async Task<AccessRequestState> RequestAsync(Guid wallId, string? note, string? shownName, bool showsAccount = false, CancellationToken ct = default)
    {
        var user = await RequesterAsync();
        await using var db = await contexts.CreateDbContextAsync(ct);
        db.CurrentUserId = user.Id;
        var wall = await PublicWallAsync(db, wallId, ct);
        var (cleanNote, cleanName) = AccessRequestRules.Clean(note, showsAccount ? null : shownName);

        await using var held = await Access.LimitLock.HoldPersonAsync(db, user.Id, ct);
        var standing = await StandingAsync(db, wallId, user.Id, ct);
        if (standing != AccessRequestPhase.CanRequest)
        {
            return new AccessRequestState(standing);
        }

        var now = clock.GetUtcNow();
        var since = now - AccessRequestRules.NewRequestWindow;
        if (await db.WallAccessRequests.CountAsync(r => r.UserId == user.Id && r.CreatedAt > since, ct) >= AccessRequestRules.NewPerAccountPerDay)
        {
            throw new AccessRequestLimitException();
        }

        if (!showsAccount)
        {
            await EnsureNamedAsync(db, user.Id, cleanName, ct);
        }

        var request = new WallAccessRequest
        {
            WallId = wallId, UserId = user.Id, Note = cleanNote, ShownName = cleanName, ShowsAccount = showsAccount, CreatedAt = now,
        };
        db.WallAccessRequests.Add(request);
        try
        {
            await db.SaveChangesAsync(ct);
            await held.CommitAsync(ct);
        }
        catch (DbUpdateException)
        {
            // Two asks at once: the other one won the unique index, and this one is that same open request. Any other failure stays one.
            // The transaction ends first: the second look takes a connection of its own.
            await held.RollbackAsync(ct);
            if (!await OpenRequestExistsAsync(wallId, user.Id, ct))
            {
                throw;
            }

            return new AccessRequestState(AccessRequestPhase.Pending);
        }

        logger.LogInformation("Request {RequestId} to join wall {WallId} filed", request.Id, wallId);
        await NotifyAdminsAsync(db, request, wall.Name, now, ct);
        return new AccessRequestState(AccessRequestPhase.Pending);
    }

    // The wall as a requester may ask it: public now, past the membership filter, and not a demo or a copy of one.
    private async Task<(Guid Id, string Name, Guid OwnerId)> PublicWallAsync(BlocwerkDbContext db, Guid wallId, CancellationToken ct)
    {
        if (!publicWalls.Enabled)
        {
            throw new AccessRequestsUnavailableException();
        }

        var wall = await db.Walls.IgnoreQueryFilters().AsNoTracking().OnlyPublic()
            .Where(w => w.Id == wallId && !w.IsDemo && w.DemoSourceWallId == null)
            .Select(w => new { w.Id, w.Name, w.OwnerId })
            .FirstOrDefaultAsync(ct);
        return wall is null ? throw new AccessRequestsUnavailableException() : (wall.Id, wall.Name, wall.OwnerId);
    }

    private async Task<User> RequesterAsync()
    {
        KioskGuard.EnsureNotKiosk(kiosk, "Asking to join a wall");
        return await currentUser.GetCurrentUserAsync();
    }

    // Where the person stands, in the order that matters: a member is none of this; an open request is pending; a block and a
    // recent decline both read "not accepted"; only then does the wall's own cap speak.
    private async Task<AccessRequestPhase> StandingAsync(BlocwerkDbContext db, Guid wallId, Guid userId, CancellationToken ct)
    {
        var isMember = await db.WallMembers.IgnoreQueryFilters().AnyAsync(m => m.WallId == wallId && m.UserId == userId, ct)
                       || await db.Walls.IgnoreQueryFilters().AnyAsync(w => w.Id == wallId && w.OwnerId == userId, ct)
                       || await Access.GymWallAccess.RoleAsync(db, wallId, userId, ct) is not null;
        if (isMember)
        {
            return AccessRequestPhase.AlreadyMember;
        }

        var coolDownStart = clock.GetUtcNow() - AccessRequestRules.CoolDown;
        var mine = db.WallAccessRequests.AsNoTracking().Where(r => r.WallId == wallId && r.UserId == userId);
        if (await mine.AnyAsync(r => r.Status == AccessRequestStatus.Pending, ct))
        {
            return AccessRequestPhase.Pending;
        }

        if (await mine.AnyAsync(r => r.Status == AccessRequestStatus.Blocked
                                     || (r.Status == AccessRequestStatus.Declined && r.DecidedAt > coolDownStart), ct))
        {
            return AccessRequestPhase.NotAccepted;
        }

        var open = await db.WallAccessRequests.CountAsync(r => r.WallId == wallId && r.Status == AccessRequestStatus.Pending, ct);
        return open >= AccessRequestRules.PendingPerWall ? AccessRequestPhase.NotTakingRequests : AccessRequestPhase.CanRequest;
    }

    private async Task<bool> OpenRequestExistsAsync(Guid wallId, Guid userId, CancellationToken ct)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        return await db.WallAccessRequests.AnyAsync(r => r.WallId == wallId && r.UserId == userId && r.Status == AccessRequestStatus.Pending, ct);
    }
}
