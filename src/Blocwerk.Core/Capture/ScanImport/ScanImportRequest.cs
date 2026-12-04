// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Capture.ScanImport;

/// <summary>EXPERIMENTAL. What <see cref="ScanPipelineImporter"/> imports.</summary>
/// <param name="SourceWallId">The wall to copy; its active geometry model must be the one the scan was processed with.</param>
/// <param name="Folder">The pipeline's output folder on this server.</param>
/// <param name="Label">Names the new wall, e.g. "scan 1".</param>
/// <param name="Detect">Run the 2D hold detection on the orthophotos.</param>
/// <param name="MmPerPx">The panels' and textures' sampling (the orthophotos are 0.5 mm/px; phone photos are about 1).</param>
/// <param name="MaxSidePx">Cap on an image's long side.</param>
/// <param name="MeshFacetId">The facet the web mesh was made for (the pipeline's main facet).</param>
/// <param name="UseRenders">Take the perspective renders (<c>panels/</c>) as panels when the folder has them, else the orthophotos.</param>
public sealed record ScanImportRequest(
    Guid SourceWallId,
    string Folder,
    string Label,
    bool Detect = true,
    double MmPerPx = 1.0,
    int MaxSidePx = 6000,
    string MeshFacetId = "0",
    bool UseRenders = true);
