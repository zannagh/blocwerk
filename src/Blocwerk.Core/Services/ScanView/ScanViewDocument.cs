// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services.ScanView;

/// <summary>What the photo viewer needs of a wall's scan (<c>GET /api/walls/{w}/scan-view</c>).</summary>
/// <param name="Schema">The schema version, 1.</param>
/// <param name="WallId">The wall.</param>
/// <param name="Panels">The live panels that have scan imagery.</param>
/// <param name="Mesh">The active model's mesh; null without one.</param>
public sealed record ScanViewDocument(int Schema, Guid WallId, IReadOnlyList<ScanViewPanel> Panels, ScanViewMesh? Mesh);
