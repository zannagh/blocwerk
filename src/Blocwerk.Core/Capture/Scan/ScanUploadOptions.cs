// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Globalization;
using Microsoft.Extensions.Configuration;

namespace Blocwerk.Core.Capture.Scan;

/// <summary>
/// How large one scan package may be, and how much the scan upload keeps on disk. Received scans are kept for weeks (<see cref="Retention.ScanRetention"/>), so these bound what waits:
/// scans per wall that are not applied yet, and bytes one user may commit in a rolling window over all walls. A site
/// admin removes a waiting scan by hand (<see cref="IWallScanService.DeleteAsync"/>).
/// </summary>
public sealed class ScanUploadOptions
{
    /// <summary>
    /// The files and raw files of one package together. Setting <c>Blocwerk:Scan:MaxPackageGb</c> /
    /// <c>SCAN__MAXPACKAGEGB</c> (1–1000, GiB); default 14.
    /// </summary>
    public long MaxPackageBytes { get; init; } = ScanPackageLimits.DefaultMaxPackageBytes;

    /// <summary>
    /// One <c>manifest.json</c>, which a begin holds in memory. Setting <c>Blocwerk:Scan:MaxManifestMb</c> /
    /// <c>SCAN__MAXMANIFESTMB</c> (1–256, MiB); default 64.
    /// </summary>
    public long MaxManifestBytes { get; init; } = ScanPackageLimits.DefaultMaxManifestBytes;

    /// <summary>
    /// Received scans one wall may hold that are not applied yet. Setting <c>Blocwerk:Scan:MaxWaitingPerWall</c> /
    /// <c>SCAN__MAXWAITINGPERWALL</c> (1–100); default 3.
    /// </summary>
    public int MaxWaitingScansPerWall { get; init; } = 3;

    /// <summary>
    /// Committed scan bytes one user may upload in <see cref="UserWindow"/>, over all walls. Setting
    /// <c>Blocwerk:Scan:MaxGbPerUser</c> / <c>SCAN__MAXGBPERUSER</c> (1–10000); default 45 GB. A package larger than this is never taken.
    /// </summary>
    public long MaxBytesPerUser { get; init; } = 45L * 1024 * 1024 * 1024;

    /// <summary>
    /// The rolling window of <see cref="MaxBytesPerUser"/>. Setting <c>Blocwerk:Scan:UserWindowDays</c> /
    /// <c>SCAN__USERWINDOWDAYS</c> (1–365); default 30 days.
    /// </summary>
    public TimeSpan UserWindow { get; init; } = TimeSpan.FromDays(30);

    /// <summary>
    /// Free space the capture store's volume keeps beyond what a scan upload still needs. Setting
    /// <c>Blocwerk:Scan:MinFreeDiskGb</c> / <c>SCAN__MINFREEDISKGB</c> (0 or more, GiB); default 10, so a small volume
    /// still takes scans. A host that evicts pods under disk pressure sets it above that point. Any other value stops the
    /// start.
    /// </summary>
    public long MinFreeDiskBytes { get; init; } = 10L * 1024 * 1024 * 1024;

    /// <summary>
    /// Whether a scan of a wall without a 3D model may be processed, as a create job that makes the wall's first model. Setting
    /// <c>Blocwerk:Scan:CreateEnabled</c> / <c>SCAN__CREATEENABLED</c> (<c>true</c>); default false: such a scan is refused
    /// ("The wall has no 3D model yet"). Switch it on once a runner advertises <c>process-scan-create</c> and the import takes a
    /// create job's result.
    /// </summary>
    public bool CreateEnabled { get; init; }

    /// <summary>The defaults, with each limit read from configuration when set.</summary>
    public static ScanUploadOptions Bind(IConfiguration? configuration)
    {
        var defaults = new ScanUploadOptions();
        return new ScanUploadOptions
        {
            MaxPackageBytes = ReadInt(configuration, "MaxPackageGb", 1, 1000) is { } size ? size * 1024L * 1024 * 1024 : defaults.MaxPackageBytes,
            MaxManifestBytes = ReadInt(configuration, "MaxManifestMb", 1, 256) is { } mb ? mb * 1024L * 1024 : defaults.MaxManifestBytes,
            MaxWaitingScansPerWall = ReadInt(configuration, "MaxWaitingPerWall", 1, 100) ?? defaults.MaxWaitingScansPerWall,
            MaxBytesPerUser = ReadInt(configuration, "MaxGbPerUser", 1, 10_000) is { } gb ? gb * 1024L * 1024 * 1024 : defaults.MaxBytesPerUser,
            UserWindow = ReadInt(configuration, "UserWindowDays", 1, 365) is { } days ? TimeSpan.FromDays(days) : defaults.UserWindow,
            MinFreeDiskBytes = ReadMinFreeDiskGb(configuration) is { } free ? free * 1024L * 1024 * 1024 : defaults.MinFreeDiskBytes,
            CreateEnabled = bool.TryParse(Read(configuration, "CreateEnabled"), out var create) && create,
        };
    }

    /// <summary>Null when unset; throws for anything but a whole number from 0 up (bounded, so the bytes never overflow).</summary>
    private static int? ReadMinFreeDiskGb(IConfiguration? configuration)
    {
        var text = Read(configuration, "MinFreeDiskGb");
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        return int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var gb) && gb is >= 0 and <= 1_000_000
            ? gb
            : throw new InvalidOperationException(
                $"SCAN__MINFREEDISKGB (Blocwerk:Scan:MinFreeDiskGb) must be a whole number of GiB, 0 to 1000000, not \"{text}\".");
    }

    private static string? Read(IConfiguration? configuration, string key) =>
        configuration?[$"Blocwerk:Scan:{key}"] ?? Environment.GetEnvironmentVariable($"SCAN__{key.ToUpperInvariant()}");

    private static int? ReadInt(IConfiguration? configuration, string key, int min, int max) =>
        int.TryParse(
            Read(configuration, key),
            NumberStyles.Integer,
            CultureInfo.InvariantCulture,
            out var value)
        && value >= min && value <= max
            ? value
            : null;
}
