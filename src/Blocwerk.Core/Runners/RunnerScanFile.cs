// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Runners;

/// <summary>One file of a scan as a runner's listing names it (<c>GET /api/runners/jobs/{id}/scan</c>).</summary>
/// <param name="Name">The package name.</param>
/// <param name="Bytes">Its size.</param>
/// <param name="Sha256">Its SHA-256 from the manifest, lowercase hex.</param>
public sealed record RunnerScanFile(string Name, long Bytes, string Sha256);
