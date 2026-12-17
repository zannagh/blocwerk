// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Capture;
using Blocwerk.Core.Data;
using Blocwerk.Core.Services;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Assets.Resolution;

/// <summary>
/// The assets the public audience may fetch from a public wall: the bytes its documents list and nothing else. The
/// lookups run on a public-only context, so the wall must be public and the 3D files belong to its active model; the
/// panel photos are narrowed to the live ones the wall document names. Reset photos, gallery images, scan files and
/// video posters are never found (<see cref="PublicAssetKinds"/>), whatever sha is asked for.
/// </summary>
internal static class PublicAssetLookups
{
    /// <summary>The asset for <paramref name="hash"/> on <paramref name="wallId"/>, or null when the public documents do not list it.</summary>
    public static async Task<ResolvedAsset?> FindAsync(
        PublicOnlyDbContextFactory publicReads, ICaptureFileStore captureFiles, Guid wallId, byte[] hash, CancellationToken ct)
    {
        await using var db = publicReads.CreateDbContext();
        if (!(await PublicWalls.GrantAsync(db, wallId, ct)).IsGranted)
        {
            return null;
        }

        return await LivePanelAsync(db, wallId, hash, ct)
            ?? await AssetBlobLookups.WallPhotoAsync(db, wallId, hash, ct)
            ?? await AssetFileLookups.TextureAsync(db, captureFiles, wallId, hash, ct)
            ?? await AssetFileLookups.MaskAsync(db, captureFiles, wallId, hash, ct)
            ?? await AssetFileLookups.SplatAsync(db, captureFiles, wallId, hash, ct);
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
