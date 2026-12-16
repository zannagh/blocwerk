// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Demo;

/// <summary>
/// The 3D view: the source wall's active geometry model (its geometry, size and frame), with its wall textures and its
/// photo-real scene, by reference: the demo's rows name the same stored files, so no byte is copied, and the capture
/// sweep keeps a file while any row names it. A scan-pipeline model's web mesh is named after the source model's id, which
/// the copy records (<see cref="WallGeometryModel.ScanMeshModelId"/>). Older and retired models, who made the model, its notes and what it was
/// derived from stay behind, and so does the scene's uncleaned copy, which the view never shows.
/// </summary>
internal static class DemoModelCopy
{
    /// <summary>Adds the active model of <paramref name="sourceId"/> to the demo wall.</summary>
    /// <param name="db">The copy's context.</param>
    /// <param name="sourceId">The wall copied from.</param>
    /// <param name="demoId">The demo wall.</param>
    /// <param name="untextured">
    /// The geometry only: no wall texture, scene or web mesh, all of them made from photos the admin withheld.
    /// </param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The source and demo model ids, or null when the source has no active model.</returns>
    public static async Task<(Guid Source, Guid Demo)?> AddAsync(
        BlocwerkDbContext db, Guid sourceId, Guid demoId, bool untextured, CancellationToken ct)
    {
        var model = await db.WallGeometryModels.AsNoTracking().FirstOrDefaultAsync(m => m.WallId == sourceId && m.IsActive, ct);
        if (model is null)
        {
            return null;
        }

        var copy = new WallGeometryModel
        {
            WallId = demoId,
            Json = model.Json,
            SchemaVersion = model.SchemaVersion,
            Source = model.Source,
            IsActive = true,
            WidthMm = model.WidthMm,
            HeightMm = model.HeightMm,
            ReprojRmsPx = model.ReprojRmsPx,
            PlanRevision = model.PlanRevision,
            FrameSource = model.FrameSource,

            // Untextured: null names the copy's own id, under which no web mesh is stored.
            ScanMeshModelId = untextured ? null : model.ScanMeshModelId ?? model.Id,
        };
        db.WallGeometryModels.Add(copy);
        if (untextured)
        {
            return (model.Id, copy.Id);
        }

        foreach (var t in await db.WallGeometryTextures.AsNoTracking().Where(t => t.GeometryModelId == model.Id).ToListAsync(ct))
        {
            db.WallGeometryTextures.Add(Texture(t, copy.Id));
        }

        foreach (var s in await db.WallGeometrySplats.AsNoTracking().Where(s => s.GeometryModelId == model.Id).ToListAsync(ct))
        {
            db.WallGeometrySplats.Add(Splat(s, copy.Id));
        }

        return (model.Id, copy.Id);
    }

    private static WallGeometryTexture Texture(WallGeometryTexture t, Guid modelId) => new()
    {
        GeometryModelId = modelId,
        FacetId = t.FacetId,
        StoredPath = t.StoredPath,
        ContentType = t.ContentType,
        SizeBytes = t.SizeBytes,
        Sha256 = t.Sha256,
        MaskStoredPath = t.MaskStoredPath,
        MaskSizeBytes = t.MaskSizeBytes,
        MaskSha256 = t.MaskSha256,
        SourceMapStoredPath = t.SourceMapStoredPath,
        SourceMapSizeBytes = t.SourceMapSizeBytes,
        AMin = t.AMin,
        AMax = t.AMax,
        BMin = t.BMin,
        BMax = t.BMax,
        WidthPx = t.WidthPx,
        HeightPx = t.HeightPx,
    };

    private static WallGeometrySplat Splat(WallGeometrySplat s, Guid modelId) => new()
    {
        GeometryModelId = modelId,
        StoredPath = s.StoredPath,
        SizeBytes = s.SizeBytes,
        Sha256 = s.Sha256,
        MobileStoredPath = s.MobileStoredPath,
        MobileSizeBytes = s.MobileSizeBytes,
        MobileSha256 = s.MobileSha256,
        SplatCount = s.SplatCount,
        LodLevelsJson = s.LodLevelsJson,
        FrameJson = s.FrameJson,
    };
}
