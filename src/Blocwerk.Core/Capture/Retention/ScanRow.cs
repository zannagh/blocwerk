// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Capture.Retention;

/// <summary>What <see cref="ScanRetention"/> reads of a scan.</summary>
internal sealed record ScanRow(
    Guid ScanId,
    Guid WallId,
    string WallName,
    WallCaptureStatus Status,
    DateTimeOffset? ReceivedAt,
    DateTimeOffset? UpdatedAt,
    bool HasPointCloud);
