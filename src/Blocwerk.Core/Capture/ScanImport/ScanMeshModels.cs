// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Capture.ScanImport;

/// <summary>
/// EXPERIMENTAL. Which stored web mesh (<see cref="ScanMeshFiles"/>) a scan-pipeline model shows: the one named after its
/// own id, or, for a demo copy, the one named after its source model's (<see cref="Entities.WallGeometryModel.ScanMeshModelId"/>).
/// </summary>
public static class ScanMeshModels
{
    /// <summary>The id the stored mesh files of <paramref name="modelId"/> are named after, or null when it is not a model of <paramref name="wallId"/>.</summary>
    /// <param name="db">A context.</param>
    /// <param name="wallId">The wall.</param>
    /// <param name="modelId">The model.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The id, or null.</returns>
    public static Task<Guid?> StoredIdAsync(BlocwerkDbContext db, Guid wallId, Guid modelId, CancellationToken ct) =>
        db.WallGeometryModels.Where(m => m.Id == modelId && m.WallId == wallId)
            .Select(m => (Guid?)(m.ScanMeshModelId ?? m.Id)).FirstOrDefaultAsync(ct);

    /// <summary>The glTF route of the wall's active scan-pipeline model, or null when it has none or its mesh is not stored.</summary>
    /// <param name="db">A context.</param>
    /// <param name="files">The capture store.</param>
    /// <param name="wallId">The wall.</param>
    /// <param name="ct">Cancellation.</param>
    /// <returns>The route, or null.</returns>
    public static async Task<string?> ActiveGltfUrlAsync(BlocwerkDbContext db, ICaptureFileStore files, Guid wallId, CancellationToken ct)
    {
        var model = await db.WallGeometryModels.Where(m => m.WallId == wallId && m.IsActive && m.Source == ScanPipelineImporter.Source)
            .Select(m => new { m.Id, Mesh = m.ScanMeshModelId ?? m.Id }).FirstOrDefaultAsync(ct);
        return model is not null && ScanMeshFiles.Exists(files, model.Mesh) ? ScanMeshFiles.GltfUrl(wallId, model.Id) : null;
    }
}
