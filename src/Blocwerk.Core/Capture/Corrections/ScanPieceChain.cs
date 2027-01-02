// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json.Nodes;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Geometry.Corrections;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Capture.Corrections;

/// <summary>What the corrections since the scan did to a model, read from the stored versions.</summary>
internal static class ScanPieceChain
{
    /// <summary>
    /// The number of the surface <paramref name="pieceId"/> becomes: the one it had in an earlier version of this model when no
    /// version since gave that number to another surface, else one above every number of the model and of the wall.
    /// </summary>
    public static async Task<int> SurfaceIndexAsync(BlocwerkDbContext db, WallGeometryModel model, string pieceId)
    {
        var taken = new HashSet<int>();
        for (var version = model; version is not null; version = await ParentAsync(db, version))
        {
            var segments = GeometryJson.SegmentFacets(JsonNode.Parse(version.Json)!.AsObject())
                .Select(x => (Facet: GeometryJson.Text(x.Facet, "id"), Index: (int)(GeometryJson.Number(x.Segment, "index") ?? 0)))
                .ToList();
            if (segments.Where(x => x.Facet == pieceId && !taken.Contains(x.Index)).Select(x => (int?)x.Index).FirstOrDefault() is { } had)
            {
                return had;
            }

            taken.UnionWith(segments.Where(x => x.Facet != pieceId).Select(x => x.Index));
        }

        var onWall = await db.WallSegments.Where(s => s.WallId == model.WallId).MaxAsync(s => s.MarkerSegmentIndex);
        return Math.Max(ScanPieces.NextIndex(model.Json), (onWall ?? -1) + 1);
    }

    /// <summary>The version <paramref name="model"/> was corrected from; null for a first one and when it is gone.</summary>
    private static async Task<WallGeometryModel?> ParentAsync(BlocwerkDbContext db, WallGeometryModel model) =>
        model.Source.StartsWith(WallGeometryCorrectionService.SourcePrefix, StringComparison.Ordinal) && model.DerivedFromModelId is { } id
            ? await db.WallGeometryModels.AsNoTracking().FirstOrDefaultAsync(m => m.Id == id && m.WallId == model.WallId)
            : null;

    /// <summary>
    /// The steps from the model the scan made to <paramref name="model"/>, oldest first; null when a version in between is
    /// gone or does not say what it did, and when the first one was itself corrected elsewhere (uploaded by hand).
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

        return JsonNode.Parse(child.Json)?["quality"]?["correction"] is null ? steps : null;
    }
}
