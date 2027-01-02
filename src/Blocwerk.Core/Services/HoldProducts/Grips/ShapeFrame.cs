// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Services.HoldProducts.Grips;

/// <summary>
/// A shape's frame where it takes over none: made from the file's hash, so equal files are the same frame, also after one
/// was unlinked. The migration that added frames fills them by the same rule.
/// </summary>
internal static class ShapeFrame
{
    /// <summary>The first sixteen bytes of the hash, read as a uuid's text reads them.</summary>
    public static Guid Of(byte[] sha) => new(sha.AsSpan(0, 16), bigEndian: true);

    /// <summary>A row's frame. An empty one, written by a server from before frames, counts as missing.</summary>
    public static Guid Effective(Guid stored, byte[] sha) => stored == Guid.Empty ? Of(sha) : stored;
}
