// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Capture.Scan.Processing;

/// <summary>
/// Turning a received scan into a wall update (<c>docs/scan-processing.md</c>): a wall owner, wall admin or site admin
/// starts it, a job of kind <c>process-scan</c> waits for the wall's own runner. Never from a kiosk. Throws
/// <see cref="ScanUploadException"/> for a refusal and <see cref="UnauthorizedAccessException"/> for a caller who may not.
/// </summary>
public interface IWallScanProcessService
{
    /// <summary>Whether the caller may start processing scans of the wall.</summary>
    Task<bool> MayProcessAsync(Guid wallId, CancellationToken ct);

    /// <summary>What the start dialog shows for the scan.</summary>
    Task<ScanProcessInfo> GetInfoAsync(Guid wallId, Guid scanId, CancellationToken ct);

    /// <summary>
    /// Queues the scan's processing job with the chosen photos (null: the manifest's photos that have a panel); returns the
    /// job's id. Refused (409) unless the scan is received or failed, the wall has an active model and no other update is open.
    /// </summary>
    Task<Guid> StartAsync(Guid wallId, Guid scanId, IReadOnlyList<ScanPanelPhoto>? photos, CancellationToken ct);
}
