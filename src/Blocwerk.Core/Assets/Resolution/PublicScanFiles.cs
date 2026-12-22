// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Access;
using Blocwerk.Core.Capture;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services.ScanView;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Assets.Resolution;

/// <summary>The scan files whoever is no member on their own device gets: of the viewer's selected zooms, whole tiles of the shown photo only, and of the applied mesh.</summary>
internal static class PublicScanFiles
{
    /// <summary>For a stranger on a public wall, whose grant is checked after the file is found.</summary>
    public static async Task<ResolvedAsset?> FindAsync(
        BlocwerkDbContext db, PublicOnlyDbContextFactory reads, ICaptureFileStore files, Guid wallId, byte[] hash, CancellationToken ct)
    {
        var file = await ShownAsync(db, files, wallId, hash, ct);
        await using var check = reads.CreateDbContext();
        if (file is null || !(await PublicWalls.GrantAsync(check, wallId, ct)).IsGranted)
        {
            return null;
        }

        // The service worker serves cached hashes without revalidation. A public scan must always go to the server.
        return file with { WallId = wallId, ListedForPublic = true, NoStore = true };
    }

    /// <summary>The file, if the scan document lists it for somebody who sees the shown photo only. Access is the caller's job.</summary>
    public static async Task<ResolvedAsset?> ShownAsync(
        BlocwerkDbContext db, ICaptureFileStore files, Guid wallId, byte[] hash, CancellationToken ct)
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

        return file is not null && files.ResolvePhysicalPath(file.StoredPath) is { } path
            ? new ResolvedAsset(AssetKind.ScanFile, file.Id, hash, file.ContentType, file.SizeBytes, path)
            : null;
    }
}
