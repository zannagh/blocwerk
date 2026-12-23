// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Visits;

/// <summary>
/// The companion app's 3D view sessions, kept as visitor links of <see cref="WallVisitScope.View3D"/> scope: a member
/// asks for one, the link is used once within <see cref="RedeemWindow"/>, and the visit it grants (the same visit
/// cookie a visitor link sets) lasts until <see cref="ViewLifetime"/> after the link was made.
/// </summary>
/// <remarks>
/// Only the token's hash is stored. The token itself is made by the caller (signed, binding link, member, wall and
/// boulder), so nothing here is derived from the device key; only the key's id is kept, so the view ends with the key.
/// Whether the member may still see the wall and the key still works is checked again when the link is used, on every
/// request after (<see cref="VisitGrantCheck"/>) and every minute in the circuit.
/// </remarks>
public sealed class View3DSessionStore(
    IDbContextFactory<BlocwerkDbContext> contexts,
    ILogger<View3DSessionStore> logger,
    TimeProvider? clock = null)
{
    /// <summary>How long a made link may wait for the app's web view to open it.</summary>
    public static readonly TimeSpan RedeemWindow = TimeSpan.FromSeconds(60);

    /// <summary>How long the 3D view's visit lasts, counted from when the link was made.</summary>
    public static readonly TimeSpan ViewLifetime = TimeSpan.FromHours(1);

    /// <summary>Live 3D view sessions (unused links still in their window, and visits still on) one member may hold.</summary>
    public const int MaxLiveSessions = 10;

    /// <summary>How long a row is kept after its visit ended, then deleted when the next link is made.</summary>
    public static readonly TimeSpan Retention = TimeSpan.FromDays(1);

    private TimeProvider Clock => clock ?? TimeProvider.System;

    /// <summary>
    /// Makes a link for <paramref name="userId"/> (whose membership the caller checked) on <paramref name="wallId"/>,
    /// opening on <paramref name="boulderId"/>; null when that boulder is not on the wall. <paramref name="makeToken"/>
    /// signs the token for the new link's id and redeem deadline.
    /// </summary>
    /// <exception cref="View3DSessionLimitException">The member holds <see cref="MaxLiveSessions"/> live sessions.</exception>
    public async Task<View3DSessionLink?> CreateAsync(
        Guid userId,
        Guid apiKeyId,
        Guid wallId,
        Guid? boulderId,
        Func<Guid, DateTimeOffset, string> makeToken,
        CancellationToken ct = default)
    {
        await using var db = await contexts.CreateDbContextAsync(ct);
        db.CurrentUserId = userId;
        if (boulderId is { } boulder && !await db.Boulders.AnyAsync(b => b.Id == boulder && b.WallId == wallId, ct))
        {
            return null;
        }

        var now = Clock.GetUtcNow();
        db.CurrentUserId = Guid.Empty;
        await db.WallVisitLinks
            .Where(l => l.Scope == WallVisitScope.View3D && l.ExpiresAt < now - Retention)
            .ExecuteDeleteAsync(ct);
        await using var held = await LimitLock.HoldPersonAsync(db, userId, ct);
        var live = await db.WallVisitLinks.CountAsync(
            l => l.Scope == WallVisitScope.View3D && l.CreatedByUserId == userId && l.ExpiresAt > now
                 && (l.RedemptionId != null || l.RedeemBy > now),
            ct);
        if (live >= MaxLiveSessions)
        {
            throw new View3DSessionLimitException();
        }

        var link = new WallVisitLink
        {
            WallId = wallId,
            CreatedByUserId = userId,
            TokenHash = string.Empty,
            CreatedAt = now,
            ExpiresAt = now + ViewLifetime,
            RedeemBy = now + RedeemWindow,
            Scope = WallVisitScope.View3D,
            BoulderId = boulderId,
            ApiKeyId = apiKeyId,
        };
        var token = makeToken(link.Id, link.RedeemBy.Value);
        link.TokenHash = VisitLinkTokens.Hash(token);
        db.WallVisitLinks.Add(link);
        await db.SaveChangesAsync(ct);
        await held.CommitAsync(ct);
        logger.LogInformation("3D view link {LinkId} made for wall {WallId} by {UserId}", link.Id, wallId, userId);
        return new View3DSessionLink(link.Id, token, link.RedeemBy.Value);
    }

    /// <summary>
    /// Uses the link: the grant for one redemption, or null unless the link is this wall's unused 3D view link, still
    /// within its redeem window, and its member may still see the wall. One conditional update decides, so of two
    /// concurrent uses exactly one wins.
    /// </summary>
    public async Task<View3DRedemption?> RedeemAsync(Guid linkId, string token, Guid wallId)
    {
        var hash = VisitLinkTokens.Hash(token);
        var now = Clock.GetUtcNow();
        var claim = Guid.NewGuid();
        await using var db = await contexts.CreateDbContextAsync(CancellationToken.None);
        db.CurrentUserId = Guid.Empty;
        var won = await db.WallVisitLinks
            .Where(l => l.Id == linkId && l.TokenHash == hash && l.WallId == wallId && l.Scope == WallVisitScope.View3D)
            .Where(l => l.RedemptionId == null && l.RedeemBy > now && l.ExpiresAt > now)
            .Where(VisitLinkCreators.StillMayInvite(db))
            .Where(View3DLinkKeys.StillLive(db, now))
            .ExecuteUpdateAsync(
                s => s.SetProperty(l => l.RedemptionId, (Guid?)claim).SetProperty(l => l.RedeemedAt, (DateTimeOffset?)now),
                CancellationToken.None);
        if (won != 1)
        {
            logger.LogWarning("3D view link {LinkId} refused: unknown, used, expired, another wall, or its member left", linkId);
            return null;
        }

        var link = await db.WallVisitLinks.AsNoTracking().SingleAsync(l => l.Id == linkId, CancellationToken.None);
        logger.LogInformation("3D view link {LinkId} used for wall {WallId}", linkId, wallId);
        var grant = new VisitGrant(link.Id, link.WallId, claim, link.ExpiresAt, WallVisitScope.View3D, link.CreatedByUserId);
        return new View3DRedemption(grant, link.BoulderId);
    }
}
