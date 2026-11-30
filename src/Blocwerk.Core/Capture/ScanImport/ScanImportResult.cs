// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Capture.ScanImport;

/// <summary>EXPERIMENTAL. What <see cref="ScanPipelineImporter"/> made.</summary>
/// <param name="WallId">The new wall.</param>
/// <param name="ModelId">Its geometry version.</param>
/// <param name="Facets">The facets that got an orthophoto (panel columns in this order).</param>
/// <param name="HasMesh">Whether the web mesh was stored for the 3D view.</param>
/// <param name="Holds">Holds the detection kept.</param>
public sealed record ScanImportResult(Guid WallId, Guid ModelId, IReadOnlyList<string> Facets, bool HasMesh, int Holds);
