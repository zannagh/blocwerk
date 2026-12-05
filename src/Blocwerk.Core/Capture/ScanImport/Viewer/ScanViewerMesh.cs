// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Capture.ScanImport.Viewer;

/// <summary>The mesh of the <see cref="ScanViewerManifest"/>; paths are relative to <c>viewer/</c>.</summary>
/// <param name="Texture">The texture's path.</param>
/// <param name="TextureWidth">Texture width, px.</param>
/// <param name="TextureHeight">Texture height, px.</param>
/// <param name="Chunks">The pieces.</param>
public sealed record ScanViewerMesh(string Texture, int TextureWidth, int TextureHeight, IReadOnlyList<ScanViewerChunk> Chunks);
