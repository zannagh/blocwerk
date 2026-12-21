// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Capture;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services.ScanView;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Assets.Resolution;

/// <summary>After the public grant, resolve only files of the viewer's selected zooms and applied mesh.</summary>
internal static class PublicScanFiles
{
    public static async Task<ResolvedAsset?> FindAsync(
        BlocwerkDbContext db, PublicOnlyDbContextFactory reads, ICaptureFileStore files, Guid wallId, byte[] hash, CancellationToken ct)
    {
        // Start with the indexed hash. An unknown hash should cost neither a scan document nor a walk of the wall.
        var candidates = await db.WallScanFiles.AsNoTracking()
            .Where(f => f.Sha256 == hash && ((f.Zoom != null && f.Zoom.Panel.WallId == wallId && f.Kind == WallScanFileKind.Tile)
                || (f.Mesh != null && f.Mesh.GeometryModel.WallId == wallId
                    && (f.Kind == WallScanFileKind.MeshChunk || f.Kind == WallScanFileKind.MeshTexture))))
            .ToListAsync(ct);
        if (candidates.Count == 0)
        {
            return null;
        }

        // Update history stays closed on the public-only context. Use the same selection as the lens document,
        // including an undo copy, the original of a crop and the tiebreak between zooms of identical photos.
        var mesh = candidates.Any(f => f.MeshId.HasValue) ? await ScanViewLiveMesh.IdAsync(db, wallId, ct) : null;
        var file = candidates.FirstOrDefault(f => mesh.HasValue && f.MeshId == mesh);
        if (file is null && candidates.Any(f => f.ZoomId.HasValue))
        {
            var zooms = await ScanViewReader.LiveZoomsAsync(db, wallId, ct);
            file = candidates.FirstOrDefault(f => zooms.Any(z => z.Zoom.Id == f.ZoomId && PublicScanTiles.Fits(f, z.Zoom, z.Crop)));
        }

        await using var check = reads.CreateDbContext();
        if (file is null || files.ResolvePhysicalPath(file.StoredPath) is not { } path || !(await PublicWalls.GrantAsync(check, wallId, ct)).IsGranted)
        {
            return null;
        }

        // The service worker serves cached hashes without revalidation. A public scan must always go to the server.
        return new ResolvedAsset(AssetKind.ScanFile, file.Id, hash, file.ContentType, file.SizeBytes, path)
        {
            WallId = wallId, ListedForPublic = true, NoStore = true,
        };
    }
}
