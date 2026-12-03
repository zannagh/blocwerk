// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services.ScanView;

/// <summary>
/// Who may see scan imagery: members of the wall (their device keys included), except read-only guests. No kiosk tablet
/// (acting as a member or not) and no share link. The imagery is made from the capture's video and can show people.
/// </summary>
public static class ScanViewAccess
{
    /// <summary>Whether <paramref name="userId"/> may see the wall's scan imagery.</summary>
    /// <param name="db">A context; its current user is set to <paramref name="userId"/>.</param>
    /// <param name="wallId">The wall.</param>
    /// <param name="userId">The signed-in user.</param>
    /// <param name="kiosk">The session's kiosk state.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>True when allowed.</returns>
    public static async Task<bool> AllowsAsync(BlocwerkDbContext db, Guid wallId, Guid userId, IKioskContext? kiosk, CancellationToken ct)
    {
        if (kiosk is { IsKiosk: true })
        {
            return false;
        }

        db.CurrentUserId = userId;
        return await db.Walls.AnyAsync(w => w.Id == wallId, ct) && !await GuestAccess.IsGuestAsync(db, wallId, userId, ct);
    }
}
