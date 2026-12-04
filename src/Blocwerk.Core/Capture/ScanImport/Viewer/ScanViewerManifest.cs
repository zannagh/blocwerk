// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Capture.ScanImport.Viewer;

/// <summary>The pipeline's <c>viewer/viewer.json</c>: the zoom tiles per photo and the mesh pieces.</summary>
/// <param name="Version">The format's version, 1.</param>
/// <param name="Photos">The photos that have tiles.</param>
/// <param name="Mesh">The mesh; null without one.</param>
public sealed record ScanViewerManifest(int Version, IReadOnlyList<ScanViewerPhoto> Photos, ScanViewerMesh? Mesh);
