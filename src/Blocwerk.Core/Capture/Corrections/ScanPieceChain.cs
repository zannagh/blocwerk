// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Geometry.Corrections;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Capture.Corrections;

/// <summary>What the corrections since the scan did to a model, read from the stored versions.</summary>
internal static class ScanPieceChain
{
    /// <summary>
    /// The steps from the model the scan made to <paramref name="model"/>, oldest first; null when a version in between is
    /// gone or does not say what it did.
    /// </summary>
    public static async Task<IReadOnlyList<GeometrySimilarity>?> ReadAsync(BlocwerkDbContext db, WallGeometryModel model)
    {
        var steps = new List<GeometrySimilarity>();
        var seen = new HashSet<Guid> { model.Id };
        var child = model;
        while (child.Source.StartsWith(WallGeometryCorrectionService.SourcePrefix, StringComparison.Ordinal))
        {
            var parent = child.DerivedFromModelId is { } id && seen.Add(id)
                ? await db.WallGeometryModels.AsNoTracking().FirstOrDefaultAsync(m => m.Id == id && m.WallId == model.WallId)
                : null;
            if (parent is null || CorrectionEdge.Of(child.Json, parent.Json) is not { } edge)
            {
                return null;
            }

            steps.Insert(0, edge.Transform);
            child = parent;
        }

        return steps;
    }
}
