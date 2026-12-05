// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services.ScanView.Transfer;

/// <summary>A <see cref="Entities.WallScanMesh"/> in a <see cref="ScanViewPackage"/>. Imported without an update session.</summary>
/// <param name="Id">The row's id (kept on import).</param>
/// <param name="GeometryModelId">Its model (the wall's active model).</param>
/// <param name="TextureWidth">The texture's width.</param>
/// <param name="TextureHeight">The texture's height.</param>
/// <param name="CreatedAt">When it was made.</param>
/// <param name="Files">Its pieces and texture.</param>
public sealed record ScanViewPackageMesh(
    Guid Id,
    Guid GeometryModelId,
    int TextureWidth,
    int TextureHeight,
    DateTimeOffset CreatedAt,
    IReadOnlyList<ScanViewPackageFile> Files);
