// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Data;
using Blocwerk.Core.Geometry;
using Blocwerk.Core.Geometry.View3D;
using Microsoft.EntityFrameworkCore;

namespace Blocwerk.Core.Services.ScanView;

/// <summary>Adds to each face of the panel cameras which way its wall faces, from the geometry model.</summary>
internal static class ScanViewFaceNormals
{
    public static async Task<List<ScanViewPanel>> AddAsync(
        BlocwerkDbContext db,
        Guid modelId,
        List<ScanViewPanel> panels,
        CancellationToken ct)
    {
        var json = await db.WallGeometryModels.AsNoTracking()
            .Where(m => m.Id == modelId)
            .Select(m => m.Json)
            .FirstOrDefaultAsync(ct);
        return Parse(json) is { } model ? panels.Select(p => With(p, model)).ToList() : panels;
    }

    // An unreadable model leaves the faces without normals; the magnifier then reads the wall's direction off the mesh.
    private static WallGeometryDocument? Parse(string? json)
    {
        try
        {
            return json is null ? null : WallGeometryDocument.Parse(json);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static ScanViewPanel With(ScanViewPanel panel, WallGeometryDocument model) =>
        panel.Camera is { Faces: { } faces } camera
            ? panel with { Camera = camera with { Faces = faces.Select(f => f with { Normal = NormalOf(model, f.Id) }).ToList() } }
            : panel;

    private static double[]? NormalOf(WallGeometryDocument model, string facetId) =>
        model.FindFacet(facetId) is { } found ? FacetFrame.From(found.Facet)?.Normal : null;
}
