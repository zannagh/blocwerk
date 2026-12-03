// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services.ScanView;

/// <summary>The wall's scan mesh in pieces with one texture.</summary>
/// <param name="Texture">The texture's file, read through <c>/a/{sha}</c>.</param>
/// <param name="TextureWidth">Texture width, px.</param>
/// <param name="TextureHeight">Texture height, px.</param>
/// <param name="Chunks">The pieces.</param>
public sealed record ScanViewMesh(string Texture, int TextureWidth, int TextureHeight, IReadOnlyList<ScanViewChunk> Chunks);
