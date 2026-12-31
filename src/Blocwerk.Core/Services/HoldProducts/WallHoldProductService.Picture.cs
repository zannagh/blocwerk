// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Assets.Resolution;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Moderation;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services.HoldProducts;

/// <summary>A wall's picture of a product: the wall's rights, and an address that changes with the picture.</summary>
public sealed partial class WallHoldProductService
{
    public async Task<HoldProductPicture?> PictureAsync(Guid wallId, Guid productId, string sha, string? shareToken)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync();
        var queuedOnly = await AccessAsync(db, wallId, shareToken) == AssetAccess.None;
        if ((queuedOnly && !await IsAppAdminAsync(db))
            || await HoldProductQueries.ResolveAsync(db, productId) is not { } id)
        {
            return null;
        }

        var own = await db.WallHoldProducts.AsNoTracking()
            .Where(o => o.WallId == wallId && o.ProductId == id && (o.Changed & WallProductFields.Image) != 0 && (!queuedOnly || o.InQueue))
            .Select(o => new { Length = (int?)o.Image!.Length, ContentType = o.ImageContentType, Sha = o.ImageSha256 })
            .FirstOrDefaultAsync();
        if (own is not null)
        {
            return Picture(id, own.Length, own.ContentType, own.Sha, sha, wallId);
        }

        if (queuedOnly)
        {
            return null;
        }

        // The shared one: approved, or waiting on the wall it was added on.
        var shared = await db.HoldProducts.AsNoTracking()
            .Where(p => p.Id == id
                && (p.Approval == HoldApproval.Approved || (p.CreatedOnWallId == wallId && p.Approval == HoldApproval.Waiting)))
            .Select(p => new { Length = (int?)p.Image!.Length, ContentType = p.ImageContentType, Sha = p.ImageSha256 })
            .FirstOrDefaultAsync();
        return Picture(id, shared?.Length, shared?.ContentType, shared?.Sha, sha, null);
    }

    private async Task<bool> IsAppAdminAsync(BlocwerkDbContext db)
    {
        if (kioskContext.IsKiosk)
        {
            return false;
        }

        try
        {
            return await currentUserService.GetCurrentUserAsync() is { } user
                && await AppAdminGuard.IsAppAdminAsync(db, user.Id, CancellationToken.None);
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static HoldProductPicture? Picture(Guid id, int? length, string? type, byte[]? stored, string asked, Guid? wallId) =>
        stored is not null && length > 0 && string.Equals(HoldProductQueries.Hex(stored), asked, StringComparison.OrdinalIgnoreCase)
            ? new HoldProductPicture(id, length.Value, type, stored, false, wallId)
            : null;

    private Task<AssetAccess> AccessAsync(BlocwerkDbContext db, Guid wallId, string? shareToken) =>
        AssetAccessGate.DecideAsync(db, wallId, shareToken, currentUserService, kioskContext, kioskKeys, CancellationToken.None, publicReads);
}
