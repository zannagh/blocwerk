// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Capture;

/// <summary>An item of a HEIC file, as its index names it: a picture, or data about one.</summary>
/// <param name="Type">Its type, for example <c>hvc1</c>, <c>Exif</c> or <c>mime</c>.</param>
/// <param name="ContentType">What a <c>mime</c> item holds; empty for the others.</param>
/// <param name="Extents">Where its bytes are; null when the index does not say (a picture made of others has none).</param>
/// <param name="Name">Where its name stands in the index; often empty.</param>
internal sealed record HeifItem(string Type, string ContentType, IReadOnlyList<ByteRange>? Extents, ByteRange Name)
{
    public bool IsExif => Type == "Exif";

    /// <summary>Gets a value indicating whether the item is data of another kind (<c>uri</c>, or a <c>mime</c> type that is not XMP).</summary>
    public bool IsOtherData => Type is "uri " or "mime" && !IsXmp;

    public bool IsXmp => Type == "mime" && ContentType.Equals("application/rdf+xml", StringComparison.OrdinalIgnoreCase);
}
