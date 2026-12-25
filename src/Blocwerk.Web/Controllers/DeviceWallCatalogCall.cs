// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Web.Controllers;

/// <summary>
/// What the two catalog controllers of the wall settings page share: the wall's admins only and never a kiosk, as the
/// page's panels are offered, and the services' refusals as <see cref="DeviceWallRefusal"/> answers them.
/// </summary>
internal static class DeviceWallCatalogCall
{
    public static async Task<IActionResult> AsAdminAsync(
        IDbContextFactory<BlocwerkDbContext> contexts,
        ICurrentUserService currentUser,
        IKioskContext kiosk,
        Guid wallId,
        Func<Task<IActionResult>> action,
        CancellationToken ct)
    {
        try
        {
            var caller = await WallCaller.ReadAsync(contexts, currentUser, wallId, ct);
            if (DeviceWallRefusal.UnlessAdmin(caller) is { } refused)
            {
                return refused;
            }

            // The services refuse a kiosk's writes themselves, not its reads; the settings page is not shown on one.
            return kiosk.IsKiosk
                ? DeviceWallRefusal.Refused(StatusCodes.Status403Forbidden, DeviceWallRefusal.AdminsOnly)
                : await action();
        }
        catch (Exception ex) when (DeviceWallRefusal.FromService(ex) is { } refusal)
        {
            return refusal;
        }
    }
}
