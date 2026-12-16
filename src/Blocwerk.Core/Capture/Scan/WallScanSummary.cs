// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Capture.Scan;

/// <summary>One scan of a wall, as the wall's settings list it.</summary>
/// <param name="ScanId">The scan.</param>
/// <param name="CreatedAt">When the upload began.</param>
/// <param name="ReceivedAt">When it was complete; null while uploading.</param>
/// <param name="Stage">What is happening with it ("Received, waiting for processing").</param>
/// <param name="DeviceModel">The phone.</param>
/// <param name="TotalBytes">The package size.</param>
/// <param name="Synthetic">A generated test package, not a real recording.</param>
/// <param name="DeletesAt">When retention deletes something of it; null when nothing is scheduled (or in a dry run).</param>
/// <param name="DeletesScan">True when the whole scan goes then, false when only its raw files.</param>
/// <param name="RawRemovedAt">When retention removed its raw files.</param>
/// <param name="RawRemoving">Retention began removing them and has not finished.</param>
/// <param name="Status">Where the scan is (uploading, received, processing, imported, failed: <see cref="ScanStates"/>).</param>
/// <param name="Placement">
/// How its last imported result was placed and how good that is (grade, accuracy, warnings, tips, size against the stored
/// model); null before an import, or when the runner gave none.
/// </param>
public sealed record WallScanSummary(
    Guid ScanId,
    DateTimeOffset CreatedAt,
    DateTimeOffset? ReceivedAt,
    string? Stage,
    string? DeviceModel,
    long TotalBytes,
    bool Synthetic = false,
    Entities.WallCaptureStatus Status = Entities.WallCaptureStatus.Draft,
    DateTimeOffset? DeletesAt = null,
    bool DeletesScan = false,
    DateTimeOffset? RawRemovedAt = null,
    bool RawRemoving = false,
    Processing.ScanPlacementReport? Placement = null);
