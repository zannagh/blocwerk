// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services.HoldProducts;

/// <summary>
/// Who may edit a shared product: whoever created it, an admin or the owner of a wall where a live hold is that product
/// (it is their wall's product page that is wrong), or an app admin.
/// </summary>
internal static class HoldProductRights
{
    public static async Task<bool> CanEditAsync(BlocwerkDbContext db, HoldProduct product, Guid userId, CancellationToken ct = default)
    {
        if (userId == Guid.Empty)
        {
            return false;
        }

        if (product.CreatedByUserId == userId || await AppAdminGuard.IsAppAdminAsync(db, userId, ct))
        {
            return true;
        }

        foreach (var wallId in await HoldProductQueries.WallsShowingAsync(db, [product.Id], ct))
        {
            if (await WallAdminGuard.IsWallAdminAsync(db, wallId, userId, ct))
            {
                return true;
            }
        }

        return false;
    }

    public static async Task EnsureCanEditAsync(BlocwerkDbContext db, HoldProduct product, Guid userId, CancellationToken ct = default)
    {
        if (!await CanEditAsync(db, product, userId, ct))
        {
            throw new UnauthorizedAccessException($"User {userId} may not edit hold product {product.Id}.");
        }
    }
}
