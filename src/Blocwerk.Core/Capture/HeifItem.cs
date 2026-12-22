// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Capture;

/// <summary>An item of a HEIC file, as its index names it: a picture, or data about one.</summary>
/// <param name="Type">Its type, for example <c>hvc1</c>, <c>Exif</c> or <c>mime</c>.</param>
/// <param name="ContentType">What a <c>mime</c> item holds; empty for the others.</param>
/// <param name="Extents">Where its bytes are; null when the index does not say, or they are not simply bytes of this file.</param>
internal sealed record HeifItem(string Type, string ContentType, IReadOnlyList<ByteRange>? Extents)
{
    public bool IsExif => Type == "Exif";

    public bool IsXmp => Type == "mime" && ContentType.Equals("application/rdf+xml", StringComparison.OrdinalIgnoreCase);
}
