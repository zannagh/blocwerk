// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Capture.Scan.Processing;

/// <summary>One file of a result zip as <c>result.json</c> lists it.</summary>
/// <param name="Name">The entry name (<c>ortho/facet-3.jpg</c>).</param>
/// <param name="Bytes">Its size.</param>
/// <param name="Sha256">Its SHA-256, lowercase hex.</param>
public sealed record ScanResultFile(string Name, long Bytes, string Sha256);
