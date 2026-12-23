// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Assets;
using Blocwerk.Core.Data;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.EarlierPhotos;

/// <summary>
/// Deletes the scaled copies of removed photos. Run right after a removal and again by every retention sweep: a file that
/// could not be deleted, or a copy a request was still writing, goes then.
/// </summary>
public sealed class RemovedPhotoFiles(RootDbContextFactory dbContextFactory, IImageVariantEraser variants)
{
    /// <summary>Deletes the scaled copies of a gallery upload from before the hashes; only its id finds them.</summary>
    /// <param name="imageId">The upload, whose row is gone.</param>
    public void DeleteOfUpload(Guid imageId) => variants.DeleteIdentity(AssetVersion.Of(ImageIdentity.UploadedGalleryImage(imageId)));

    /// <summary>Deletes what is left of every removed photo, or of one wall's.</summary>
    /// <param name="wallId">The wall, or null for all.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>How many files went.</returns>
    public async Task<int> DeleteAsync(Guid? wallId, CancellationToken ct)
    {
        await using var db = dbContextFactory.CreateDbContext();
        var hashes = await db.WallRemovedPhotos.IgnoreQueryFilters().AsNoTracking()
            .Where(p => wallId == null || p.WallId == wallId).Select(p => p.PhotoSha256).ToListAsync(ct);
        var deleted = hashes.Sum(h => variants.DeleteHashed(ContentHash.ToHex(h)!));

        // Copies from before the hashes lie in a folder per picture.
        var panels = await db.WallPanels.IgnoreQueryFilters().AsNoTracking()
            .Where(p => p.PhotoRemovedAt != null && (wallId == null || p.WallId == wallId)).Select(p => p.Id).ToListAsync(ct);
        var resets = await db.WallResets.IgnoreQueryFilters().AsNoTracking()
            .Where(r => r.PhotoRemovedAt != null && (wallId == null || r.WallId == wallId))
            .Select(r => new { r.Id, r.WallId, r.Generation }).ToListAsync(ct);
        var walls = resets.Select(r => r.WallId).Distinct().ToList();
        IEnumerable<object?[]> folders =
        [
            .. panels.Select(id => ImageIdentity.PanelPhoto(id, ImageIdentity.LiveSlot)),
            .. panels.Select(id => ImageIdentity.PanelPhoto(id, ImageIdentity.StagedSlot)),
            .. resets.Select(r => ImageIdentity.WallGenerationPhoto(r.WallId, r.Generation)),
            .. resets.Select(r => ImageIdentity.LegacyGalleryImage(r.WallId, WallGallerySource.ResetPhoto, r.Id)),
            .. walls.Select(ImageIdentity.WallPhoto),
            .. walls.Select(ImageIdentity.StagedWallPhoto),
            .. walls.Select(id => ImageIdentity.LegacyGalleryImage(id, WallGallerySource.WallPhoto, id)),
        ];
        return deleted + folders.Sum(f => variants.DeleteIdentity(AssetVersion.Of(f)));
    }
}
