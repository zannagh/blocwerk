// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Contracts.Assets;
using Blocwerk.Core.Assets.Resolution;
using Blocwerk.Core.Capture;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Services.ScanView;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Assets.Manifest;

/// <summary>
/// The wall's live scan mesh (<see cref="ScanViewLiveMesh"/>, what the 3D view draws): its pieces and its texture, in
/// the <c>view3d</c> tier, so "Save 3D offline" keeps them. Only for the classes that may fetch scan files. The zoom
/// tiles of the photo magnifier are scan files too, but no part of the 3D view, and stay cached on use.
/// </summary>
internal static class ManifestScanMeshEntries
{
    public static async Task<List<ManifestAsset>> ScanMeshAsync(
        BlocwerkDbContext db, ICaptureFileStore files, Guid wallId, ManifestAudience audience, CancellationToken ct)
    {
        if (!ManifestAudiences.Lists(audience, AssetKind.ScanFile) || await ScanViewLiveMesh.IdAsync(db, wallId, ct) is not { } meshId)
        {
            return [];
        }

        var rows = await db.WallScanFiles.AsNoTracking()
            .Where(f => f.MeshId == meshId && (f.Kind == WallScanFileKind.MeshChunk || f.Kind == WallScanFileKind.MeshTexture))
            .Select(f => new { f.Id, f.Kind, f.StoredPath, f.ContentType, f.SizeBytes, f.Sha256 })
            .ToListAsync(ct);
        return rows.Where(f => files.ResolvePhysicalPath(f.StoredPath) is not null)
            .Select(f => new ManifestAsset
            {
                Sha = ContentHash.ToHex(f.Sha256),
                Kind = f.Kind == WallScanFileKind.MeshTexture ? ManifestAssetKinds.MeshTexture : ManifestAssetKinds.MeshChunk,
                Id = f.Id,
                Type = f.ContentType,
                Bytes = f.SizeBytes,
                Tier = ManifestTiers.View3d,
            })
            .ToList();
    }
}
