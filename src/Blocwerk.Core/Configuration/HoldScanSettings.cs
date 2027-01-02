// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Configuration;

/// <summary>Hold scans kept on the site (<c>Blocwerk:HoldScans</c>): whether they are taken, and how much room they get.</summary>
public sealed class HoldScanSettings
{
    public bool Enabled { get; init; }

    public long MaxBytesPerUser { get; init; } = 5L * 1024 * 1024 * 1024;

    public long MaxTotalBytes { get; init; } = 50L * 1024 * 1024 * 1024;

    /// <summary>Nothing is stored while the volume has less than this free.</summary>
    public long MinFreeDiskBytes { get; init; } = 10L * 1024 * 1024 * 1024;
}
