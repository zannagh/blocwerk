// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json;
using Blocwerk.Core.Capture.Replay;
using Blocwerk.Core.Capture.Scan;

namespace Blocwerk.Core.Tests.Scan;

/// <summary>A begin from a typed manifest: the service itself takes the manifest's text.</summary>
internal static class ScanBeginExtensions
{
    public static Task<ScanUploadState> BeginAsync(this IWallScanService scans, Guid wallId, ScanManifest manifest, CancellationToken ct) =>
        scans.BeginAsync(wallId, manifest.ToJson(), ct);

    public static string ToJson(this ScanManifest manifest) => JsonSerializer.Serialize(manifest, CapturePackageFiles.Json);
}
