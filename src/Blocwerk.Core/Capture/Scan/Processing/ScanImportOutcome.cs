// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Capture.Scan.Processing;

/// <summary>What an import of a scan job's result did.</summary>
/// <param name="ScanId">The scan.</param>
/// <param name="JobId">The job whose result it was.</param>
/// <param name="Status">The scan's state after it (<see cref="WallCaptureStatus.Imported"/> or <see cref="WallCaptureStatus.ProcessingFailed"/>).</param>
/// <param name="Stage">The scan's line (the reason, when it failed).</param>
/// <param name="RefreshId">The update run it opened; null when nothing was imported now.</param>
public sealed record ScanImportOutcome(Guid ScanId, Guid JobId, WallCaptureStatus Status, string? Stage, Guid? RefreshId);
