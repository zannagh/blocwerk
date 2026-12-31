// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Services.HoldProducts;

/// <summary>
/// Who may change a shared product's name, manufacturer, buy link and picture: whoever created it, and app admins. Nobody
/// else, not even an admin of a wall whose holds are that product: a product shows on every wall that uses it, so letting
/// any wall's admin point one hold at a product and then change its link would let them change it for every gym. Wall
/// editors choose existing products for their holds and create new ones.
/// </summary>
internal static class HoldProductRights
{
    public static async Task<bool> CanEditAsync(BlocwerkDbContext db, HoldProduct product, Guid userId, CancellationToken ct = default) =>
        userId != Guid.Empty
        && (await AppAdminGuard.IsAppAdminAsync(db, userId, ct)
            || (product.CreatedByUserId == userId && await MayStillEditDirectlyAsync(db, product, userId, ct)));

    // Until it is approved a creator's edit applies at once, and shows on the wall the product was added on: only while
    // they may still edit that wall. An approved product's edit is only a proposal.
    private static async Task<bool> MayStillEditDirectlyAsync(BlocwerkDbContext db, HoldProduct product, Guid userId, CancellationToken ct) =>
        product.Approval == Enums.HoldApproval.Approved
        || product.CreatedOnWallId is not { } wallId
        || await WallAdminGuard.IsWallModeratorOrAboveAsync(db, wallId, userId, ct);

    public static async Task EnsureCanEditAsync(BlocwerkDbContext db, HoldProduct product, Guid userId, CancellationToken ct = default)
    {
        if (!await CanEditAsync(db, product, userId, ct))
        {
            throw new UnauthorizedAccessException($"User {userId} may not edit hold product {product.Id}.");
        }
    }
}
