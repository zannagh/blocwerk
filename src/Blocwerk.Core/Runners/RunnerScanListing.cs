// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Runners;

/// <summary>The files of a scan job's scan, for its runner (<c>docs/scan-processing.md</c>, "Scan files").</summary>
/// <param name="ScanId">The scan.</param>
/// <param name="ManifestBytes">The size of <c>manifest.json</c> as uploaded.</param>
/// <param name="ManifestSha256">Its SHA-256.</param>
/// <param name="Files">Every package file.</param>
public sealed record RunnerScanListing(Guid ScanId, long ManifestBytes, string ManifestSha256, IReadOnlyList<RunnerScanFile> Files);
