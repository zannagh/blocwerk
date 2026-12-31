// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Enums;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services.HoldProducts;

/// <summary>
/// Serving a product picture. An approved product's picture is public; a waiting or rejected product's picture, and the
/// picture of a proposed change, only reach the product's creator and app admins (HoldProductViewer).
/// </summary>
public sealed partial class HoldProductService
{
    public async Task<HoldProductPicture?> PictureAsync(Guid productId, bool proposed)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync();
        if (await HoldProductQueries.ResolveAsync(db, productId) is not { } id)
        {
            return null;
        }

        var row = await db.HoldProducts.AsNoTracking().Where(p => p.Id == id).Select(p => new
        {
            p.Approval, p.CreatedByUserId, p.ProposalApproval,
            Length = proposed ? p.ProposedImage!.Length : p.Image!.Length,
            ContentType = proposed ? p.ProposedImageContentType : p.ImageContentType,
            Sha = proposed ? p.ProposedImageSha256 : p.ImageSha256,
        }).SingleAsync();
        if (row.Sha is null || row.Length == 0 || (proposed && row.ProposalApproval != HoldApproval.Waiting))
        {
            return null;
        }

        var hidden = proposed || row.Approval != HoldApproval.Approved;
        if (hidden && !(await ViewerAsync(db)).SeesAllOf(row.CreatedByUserId))
        {
            return null;
        }

        return new HoldProductPicture(id, row.Length, row.ContentType, row.Sha, proposed);
    }

    public async Task<byte[]?> PictureBytesAsync(HoldProductPicture picture)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync();
        if (picture.WallId is { } wallId)
        {
            var own = await db.WallHoldProducts.AsNoTracking()
                .Where(o => o.WallId == wallId && o.ProductId == picture.ProductId)
                .Select(o => new { Bytes = o.Image, Sha = o.ImageSha256 }).FirstOrDefaultAsync();
            return own?.Sha is { } hash && hash.AsSpan().SequenceEqual(picture.Sha256) ? own.Bytes : null;
        }

        var rows = db.HoldProducts.AsNoTracking().Where(p => p.Id == picture.ProductId);
        var read = picture.Proposed
            ? await rows.Select(p => new { Bytes = p.ProposedImage, Sha = p.ProposedImageSha256 }).FirstOrDefaultAsync()
            : await rows.Select(p => new { Bytes = p.Image, Sha = p.ImageSha256 }).FirstOrDefaultAsync();

        // Bytes and hash in one read: a picture replaced since the check is not served under the old ETag (nor, by that
        // path, a picture whose approval was never checked).
        return read?.Sha is { } sha && sha.AsSpan().SequenceEqual(picture.Sha256) ? read.Bytes : null;
    }
}
