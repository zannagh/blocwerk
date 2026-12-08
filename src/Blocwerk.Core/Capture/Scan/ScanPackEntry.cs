// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Capture.Scan;

/// <summary>One file in a pack's index: where its bytes lie after the index, and its size and hash as the manifest has them.</summary>
/// <param name="Name">The file's name in the manifest.</param>
/// <param name="Offset">Where its bytes start, counted from the first byte after the index.</param>
/// <param name="Bytes">Its size.</param>
/// <param name="Sha256">Its SHA-256, lowercase hex.</param>
public sealed record ScanPackEntry(string? Name, long? Offset, long? Bytes, string? Sha256);
