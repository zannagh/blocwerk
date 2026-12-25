// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Capture.Scan.Progress;

/// <summary>The state of a wall's newest 3D scan for the line on the wall's page.</summary>
/// <param name="ScanId">The scan.</param>
/// <param name="Step">Where it is.</param>
/// <param name="FirstContent">The wall has no photo and no holds yet: the scan is what makes it.</param>
/// <param name="SecondsLeft">The remaining time of the processing, when it is known.</param>
/// <param name="Reason">Why it stopped; only for the wall's admins.</param>
/// <param name="CanStart">The viewer may start it, or start it again, and that can help.</param>
/// <param name="ScanAgain">The viewer may start scans, but this one can only be replaced by another.</param>
public sealed record ScanProgress(
    Guid ScanId, ScanProgressStep Step, bool FirstContent, double? SecondsLeft = null, string? Reason = null, bool CanStart = false,
    bool ScanAgain = false);
