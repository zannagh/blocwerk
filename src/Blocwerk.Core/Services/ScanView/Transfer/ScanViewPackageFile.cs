// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Services.ScanView.Transfer;

/// <summary>A <see cref="WallScanFile"/> in a <see cref="ScanViewPackage"/>; its bytes are the zip entry <see cref="Entry"/>.</summary>
/// <param name="Id">The row's id (kept on import).</param>
/// <param name="Kind">What it is.</param>
/// <param name="Level">A tile's level.</param>
/// <param name="Col">A tile's column; a mesh piece's number.</param>
/// <param name="Row">A tile's row.</param>
/// <param name="BoxJson">A mesh piece's box, or null.</param>
/// <param name="ContentType">How it is served.</param>
/// <param name="SizeBytes">Its size.</param>
/// <param name="Sha256">Its hash (hex), checked on import.</param>
/// <param name="Entry">The zip entry with its bytes.</param>
public sealed record ScanViewPackageFile(
    Guid Id,
    WallScanFileKind Kind,
    int Level,
    int Col,
    int Row,
    string? BoxJson,
    string ContentType,
    long SizeBytes,
    string Sha256,
    string Entry);
