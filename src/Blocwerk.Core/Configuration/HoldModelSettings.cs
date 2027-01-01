// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Configuration;

/// <summary>What products' 3D shapes may take of the volume they share with photos and keys (<c>Blocwerk:HoldModels</c>).</summary>
public sealed class HoldModelSettings
{
    public long MaxBytesPerWall { get; init; } = 100L * 1024 * 1024;

    public long MaxTotalBytes { get; init; } = 5L * 1024 * 1024 * 1024;

    public long UploadsPerHour { get; init; } = 60;

    /// <summary>Nothing is stored while the volume has less than this free.</summary>
    public long MinFreeDiskBytes { get; init; } = 2L * 1024 * 1024 * 1024;
}
