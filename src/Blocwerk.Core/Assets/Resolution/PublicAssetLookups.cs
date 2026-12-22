// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Assets.Resolution;

/// <summary>
/// The photos the public audience may fetch from a public wall. Scan files have their own lookup in PublicScanFiles. The
/// lookups run on a public-only context and lift none of its filters, so the wall must be public; the panel photos are
/// narrowed to the live ones the wall document names, and the wall row's own photo is found only while no live centre
/// panel stands for the wall (<see cref="CoverPhotoShas"/>). Reset photos, gallery images, 3D files and video
/// posters are never found (<see cref="PublicAssetKinds"/>), whatever sha is asked for.
/// </summary>
internal static class PublicAssetLookups
{
    /// <summary>The asset for <paramref name="hash"/> on <paramref name="wallId"/>, or null when the public documents do not list it.</summary>
    public static async Task<ResolvedAsset?> FindAsync(
        PublicOnlyDbContextFactory publicReads, Guid wallId, byte[] hash, CancellationToken ct)
    {
        await using var db = publicReads.CreateDbContext();
        if (!(await PublicWalls.GrantAsync(db, wallId, ct)).IsGranted)
        {
            return null;
        }

        return await LivePanelAsync(db, wallId, hash, ct) ?? await WallPhotoAsync(db, wallId, hash, ct);
    }

    /// <summary>
    /// The stored bytes of an asset <see cref="FindAsync"/> found, read on a public-only context again: the wall must still
    /// be public, and no filter is lifted for the bytes either.
    /// </summary>
    public static async Task<byte[]?> LoadAsync(PublicOnlyDbContextFactory publicReads, ResolvedAsset asset, CancellationToken ct)
    {
        await using var db = publicReads.CreateDbContext();
        var id = asset.RowId;
        var sha = asset.Sha256;
        return asset.Kind switch
        {
            AssetKind.Panel => await db.WallPanels.AsNoTracking()
                .Where(p => p.Id == id && p.PhotoSha256 == sha).Select(p => p.Photo).FirstOrDefaultAsync(ct),
            AssetKind.WallPhoto => await WithoutCentrePhoto(db)
                .Where(w => w.Id == id && w.PhotoSha256 == sha).Select(w => w.Photo).FirstOrDefaultAsync(ct),
            _ => null,
        };
    }

    private static IQueryable<Wall> WithoutCentrePhoto(BlocwerkDbContext db) => db.Walls.AsNoTracking()
        .Where(w => !db.WallPanels.Any(p => p.WallId == w.Id && p.Col == 0 && p.Row == 0 && p.Photo != null));

    // On the context's own wall filter: no filter is lifted on the public path.
    private static async Task<ResolvedAsset?> WallPhotoAsync(BlocwerkDbContext db, Guid wallId, byte[] hash, CancellationToken ct)
    {
        var row = await WithoutCentrePhoto(db)
            .Where(w => w.Id == wallId && w.Photo != null && w.PhotoSha256 == hash)
            .Select(w => new { w.Id, w.PhotoContentType, Length = w.Photo!.Length })
            .FirstOrDefaultAsync(ct);
        return row is null ? null : new ResolvedAsset(AssetKind.WallPhoto, row.Id, hash, row.PhotoContentType ?? "image/jpeg", row.Length);
    }

    private static async Task<ResolvedAsset?> LivePanelAsync(BlocwerkDbContext db, Guid wallId, byte[] hash, CancellationToken ct)
    {
        var live = await LiveWallHolds.LoadPanelIdsAsync(db, wallId, ct);
        var row = await db.WallPanels.AsNoTracking()
            .Where(p => live.Contains(p.Id) && p.WallId == wallId && p.Photo != null && p.PhotoSha256 == hash)
            .Select(p => new { p.Id, p.PhotoContentType, Length = p.Photo!.Length })
            .FirstOrDefaultAsync(ct);
        return row is null
            ? null
            : new ResolvedAsset(AssetKind.Panel, row.Id, hash, row.PhotoContentType ?? "image/jpeg", row.Length);
    }
}
