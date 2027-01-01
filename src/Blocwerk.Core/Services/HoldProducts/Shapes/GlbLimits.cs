// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services.HoldProducts.Shapes;

/// <summary>The bounds of a hold's model, checked before memory is taken for what a file claims.</summary>
public static class GlbLimits
{
    public const int MaxBytes = 5 * 1024 * 1024;

    internal const int MaxJsonBytes = 256 * 1024;

    internal const int MaxVertices = 200_000;

    internal const int MaxIndices = 3 * 200_000;

    internal const int MaxNodes = 256;

    /// <summary>The largest texture read; a stored one is at most <see cref="StoredTextureEdge"/>.</summary>
    internal const int MaxTextureEdge = 4096;

    internal const int StoredTextureEdge = 2048;
}
