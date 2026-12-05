// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Abstractions;
using Blocwerk.Core.Data;
using Blocwerk.Core.Entities;
using Blocwerk.Core.Enums;
using Blocwerk.Core.Geometry;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Blocwerk.Core.Capture.ScanImport;

/// <summary>
/// EXPERIMENTAL, development only. Shows what a wall would look like if its update came from the offline scan
/// pipeline: copies a wall (name, owner, segments, active geometry model) into a NEW wall, whose geometry version
/// takes the pipeline's orthophotos as facet textures and its web mesh as the 3D view, and whose panels are the
/// orthophotos (one per facet, in a row), with the app's own hold detection run on them. The source wall is
/// left untouched, so both can be compared side by side.
/// </summary>
public sealed partial class ScanPipelineImporter(
    IDbContextFactory<BlocwerkDbContext> dbContextFactory,
    ICaptureFileStore files,
    IHoldDetectionService holdDetection,
    ILogger<ScanPipelineImporter> logger,
    IHoldEnrichmentService? holdEnrichment = null,
    ScanPointCloud? pointCloud = null)
{
    /// <summary>The <see cref="WallGeometryModel.Source"/> of an imported version.</summary>
    public const string Source = "scan-pipeline";

    /// <summary>Imports <paramref name="request"/>; see the class summary.</summary>
    public async Task<ScanImportResult> ImportAsync(ScanImportRequest request, CancellationToken ct)
    {
        var folder = new ScanPipelineFolder(request.Folder);
        folder.EnsureValid();
        await using var db = await dbContextFactory.CreateDbContextAsync(ct);
        var source = await db.Walls.IgnoreQueryFilters().Include(w => w.Segments)
            .FirstOrDefaultAsync(w => w.Id == request.SourceWallId, ct)
            ?? throw new InvalidOperationException("Source wall not found.");
        var sourceModel = await db.WallGeometryModels.AsNoTracking()
            .FirstOrDefaultAsync(m => m.WallId == source.Id && m.IsActive, ct)
            ?? throw new InvalidOperationException("The source wall has no active geometry model.");
        var doc = WallGeometryDocument.Parse(sourceModel.Json)
            ?? throw new InvalidOperationException("The source wall's geometry model does not parse.");

        var images = LoadImages(folder, doc, request);
        var place = ScanPlaceAngles.Load(folder);
        await KeepPointCloudAsync(request.Folder, source.Id, ct);
        var wall = CopyWall(db, source, request.Label, place);
        var model = NewModel(wall, sourceModel, request, place);
        db.WallGeometryModels.Add(model);
        foreach (var image in images)
        {
            db.WallGeometryTextures.Add(await TextureAsync(model.Id, image, ct));
        }

        var sources = request.UseRenders ? ScanPanelRenders.Load(folder, doc) : null;
        var panels = AddPanels(db, wall, sources ?? images.Select((image, i) => ScanPanelSource.Of(image, i)).ToList());
        await db.SaveChangesAsync(ct);
        var meshFacet = folder.MeshGltf() is null ? null : doc.FindFacet(request.MeshFacetId)?.Facet;
        if (meshFacet is not null)
        {
            await ScanMeshFiles.StoreAsync(files, folder, wall.Id, model.Id, meshFacet, ct);
        }

        var holds = request.Detect ? await DetectAsync(db, wall, panels, ct) : 0;
        logger.LogInformation(
            "Scan import {Label}: wall {WallId} from {SourceWallId}, model {ModelId}, {Facets} facets, {Panels} panels ({Kind}), mesh {Mesh}, {Holds} holds",
            request.Label, wall.Id, source.Id, model.Id, images.Count, panels.Count, sources is null ? "orthophotos" : "renders", meshFacet is not null, holds);
        return new ScanImportResult(wall.Id, model.Id, images.Select(i => i.FacetId).ToList(), meshFacet is not null, holds);
    }

    /// <summary>The scan's cleaned point cloud, kept with the scan (the source wall's) when the pipeline wrote one.</summary>
    private async Task KeepPointCloudAsync(string folder, Guid sourceWallId, CancellationToken ct)
    {
        if (pointCloud is not null && await pointCloud.CheckAsync(folder, sourceWallId, ct) is { } cloud)
        {
            await pointCloud.StoreAsync(cloud, ct);
        }
    }

    /// <summary>The imported version: the source wall's model with the angles the scan measured, marked as the scan pipeline's.</summary>
    private static WallGeometryModel NewModel(
        Wall wall, WallGeometryModel sourceModel, ScanImportRequest request, WallGeometryDocument? place) => new()
    {
        WallId = wall.Id,
        Json = place is null ? sourceModel.Json : ScanPlaceAngles.Patch(sourceModel.Json, place),
        SchemaVersion = sourceModel.SchemaVersion,
        Source = Source,
        IsActive = true,
        FrameSource = WallGeometryFrameSource.Features,
        DerivedFromModelId = sourceModel.Id,
        WidthMm = sourceModel.WidthMm,
        HeightMm = sourceModel.HeightMm,
        Notes = $"Experimental import of {request.Label} from the scan pipeline ({request.Folder}).",
    };

    private static List<ScanOrthoImage> LoadImages(ScanPipelineFolder folder, WallGeometryDocument doc, ScanImportRequest request)
    {
        var images = new List<ScanOrthoImage>();
        foreach (var facet in doc.Segments.SelectMany(s => s.Facets))
        {
            if (folder.FacetImage(facet.Id) is { } path)
            {
                images.Add(ScanOrthoImage.Load(path, facet, request.MmPerPx, request.MaxSidePx));
            }
        }

        return images.Count > 0
            ? images
            : throw new InvalidOperationException("No orthophoto in the folder matches a facet of the source wall's model.");
    }

    private static List<(WallPanel Panel, ScanPanelSource Source)> AddPanels(
        BlocwerkDbContext db, Wall wall, IReadOnlyList<ScanPanelSource> sources)
    {
        var panels = new List<(WallPanel Panel, ScanPanelSource Source)>();
        foreach (var source in sources)
        {
            var panel = NewPanel(wall, source);
            db.WallPanels.Add(panel);
            panels.Add((panel, source));
        }

        return panels;
    }

    /// <summary>
    /// A panel of the imported wall, at the wall's current generation: the copy keeps the source wall's generation,
    /// and a panel behind it would show as "last generation, needs update" with its holds hidden.
    /// </summary>
    internal static WallPanel NewPanel(Wall wall, ScanPanelSource source) => new()
    {
        WallId = wall.Id,
        Col = source.Col,
        Row = source.Row,
        Photo = source.Jpeg,
        PhotoContentType = "image/jpeg",
        Generation = wall.CurrentGeneration,
    };

    /// <summary>
    /// A copy of <paramref name="source"/>. Its typed angle stays; the segments take the angles the scan measured when
    /// the pipeline placed it (<paramref name="place"/>), otherwise the source wall's.
    /// </summary>
    private static Wall CopyWall(BlocwerkDbContext db, Wall source, string label, WallGeometryDocument? place)
    {
        var wall = new Wall
        {
            Name = $"{source.Name} ({label})",
            Description = "Experimental: imported from the scan pipeline.",
            OwnerId = source.OwnerId,
            Angle = source.Angle,
            UsesMultipleImages = true,
            GlyphsEnabled = source.GlyphsEnabled,
            MarkerSizeMm = source.MarkerSizeMm,
            CurrentGeneration = source.CurrentGeneration,
        };
        db.Walls.Add(wall);
        db.WallMembers.Add(new WallMember { UserId = source.OwnerId, WallId = wall.Id, Role = WallRole.Admin });
        var segments = new List<WallSegment>();
        foreach (var s in source.Segments)
        {
            segments.Add(new WallSegment
            {
                WallId = wall.Id,
                Name = s.Name,
                Angle = s.Angle,
                Yaw = s.Yaw,
                Kind = s.Kind,
                SortOrder = s.SortOrder,
                MarkerSegmentIndex = s.MarkerSegmentIndex,
                MeasuredAngle = s.MeasuredAngle,
                MeasuredYaw = s.MeasuredYaw,
            });
        }

        if (place is not null)
        {
            WallGeometrySummary.ApplyMeasured(place, segments);
        }

        db.WallSegments.AddRange(segments);
        return wall;
    }

    private async Task<WallGeometryTexture> TextureAsync(Guid modelId, ScanOrthoImage image, CancellationToken ct)
    {
        var stored = await files.SaveAsync(image.Jpeg, ".jpg", ct);
        return new WallGeometryTexture
        {
            GeometryModelId = modelId,
            FacetId = image.FacetId,
            StoredPath = stored,
            SizeBytes = image.Jpeg.Length,
            Sha256 = System.Security.Cryptography.SHA256.HashData(image.Jpeg),
            AMin = image.Bounds.AMin,
            AMax = image.Bounds.AMax,
            BMin = image.Bounds.BMin,
            BMax = image.Bounds.BMax,
            WidthPx = image.WidthPx,
            HeightPx = image.HeightPx,
        };
    }
}
