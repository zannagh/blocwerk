// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Runners;

namespace Blocwerk.Core.Capture.Scan.Processing;

/// <summary>What the "Process this scan" dialog shows for one scan.</summary>
/// <param name="ScanId">The scan.</param>
/// <param name="Photos">The package's photos with the panel the manifest gives them (null: not known yet).</param>
/// <param name="HasActiveModel">The wall has an active 3D model; without one, processing makes its first model from the scan.</param>
/// <param name="OpenUpdate">Another update of the wall is open.</param>
/// <param name="Blocked">Why processing cannot start now, or null.</param>
/// <param name="JobId">The scan's current processing job, or null.</param>
/// <param name="Runner">Whether a scan computer can take the scan now; a notice only, starting is never blocked. Null while the scan's own job is claimed or running.</param>
/// <param name="ConfirmBlocked">Why the reader cannot bring this scan's result onto the wall (confirm its first 3D model, or have an update prepared), a sentence to show before they start; null when they can.</param>
public sealed record ScanProcessInfo(
    Guid ScanId,
    IReadOnlyList<ScanPanelPhoto> Photos,
    bool HasActiveModel,
    bool OpenUpdate,
    string? Blocked,
    Guid? JobId,
    ScanRunnerAvailability? Runner,
    string? ConfirmBlocked = null);
