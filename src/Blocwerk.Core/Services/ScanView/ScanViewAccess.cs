// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Assets.Partition;
using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services.ScanView;

/// <summary>
/// Who may see scan imagery: members of the wall (their device keys included), except read-only guests. A kiosk tablet
/// (with nobody picked, or acting as a member) only when a wall admin turned on <c>Wall.ShowScanViewOnKiosk</c> for the
/// tablet's own wall, and only while its kiosk key is live. Never a share link. The imagery is made from the capture's
/// video and can show people.
/// </summary>
public static class ScanViewAccess
{
    /// <summary>Whether the caller may see the wall's scan imagery.</summary>
    /// <param name="db">A context; its current user is set to <paramref name="userId"/>.</param>
    /// <param name="wallId">The wall.</param>
    /// <param name="userId">The signed-in user, or null for a tablet with nobody picked.</param>
    /// <param name="kiosk">The session's kiosk state.</param>
    /// <param name="kioskKeys">Checks a kiosk's key is still live; without it a kiosk gets nothing.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>True when allowed.</returns>
    public static async Task<bool> AllowsAsync(
        BlocwerkDbContext db,
        Guid wallId,
        Guid? userId,
        IKioskContext? kiosk,
        IKioskKeyValidator? kioskKeys,
        CancellationToken ct)
    {
        if (kiosk is { IsKiosk: true })
        {
            return await KioskAllowsAsync(
                db,
                wallId,
                userId,
                kiosk,
                kioskKeys,
                ct);
        }

        if (userId is not { } id || id == Guid.Empty)
        {
            return false;
        }

        db.CurrentUserId = id;
        return await db.Walls.AnyAsync(w => w.Id == wallId, ct) && !await GuestAccess.IsGuestAsync(db, wallId, id, ct);
    }

    /// <summary>
    /// A tablet: only its own wall, only with a live key, only when the wall's admin opted in, and a guest picked at the
    /// tablet still gets nothing.
    /// </summary>
    private static async Task<bool> KioskAllowsAsync(
        BlocwerkDbContext db,
        Guid wallId,
        Guid? userId,
        IKioskContext kiosk,
        IKioskKeyValidator? kioskKeys,
        CancellationToken ct)
    {
        if (KioskViewing.ViewableWallId(kiosk) != wallId || !await KioskCacheRules.KeyIsLiveAsync(kiosk, wallId, kioskKeys, ct))
        {
            return false;
        }

        var optedIn = await db.Walls.IgnoreQueryFilters()
            .AnyAsync(w => w.Id == wallId && w.IsActive && w.ShowScanViewOnKiosk, ct);
        if (!optedIn)
        {
            return false;
        }

        if (userId is not { } id || id == Guid.Empty)
        {
            return true;
        }

        db.CurrentUserId = id;
        return !await GuestAccess.IsGuestAsync(db, wallId, id, ct);
    }
}
