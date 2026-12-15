// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Capture.Scan;

/// <summary>
/// The states of a scan once its package arrived (<see cref="WallCaptureStatus.Received"/> and the processing states after
/// it), and what each allows. See <c>docs/scan-processing.md</c>.
/// </summary>
public static class ScanStates
{
    /// <summary>The package is complete: received, or any processing state after it.</summary>
    public static bool IsReceived(WallCaptureStatus status) =>
        status is >= WallCaptureStatus.Received and <= WallCaptureStatus.ProcessingFailed or WallCaptureStatus.ModelProposed;

    /// <summary>Counts against the wall's waiting scans: received, on its way to an update, or its proposed model waits.</summary>
    public static bool IsWaiting(WallCaptureStatus status) =>
        status is >= WallCaptureStatus.Received and <= WallCaptureStatus.Importing or WallCaptureStatus.ModelProposed;

    /// <summary>Processing may start (or start again): received and never processed, or failed.</summary>
    public static bool MayStart(WallCaptureStatus status) =>
        status is WallCaptureStatus.Received or WallCaptureStatus.ProcessingFailed;

    /// <summary>A site admin may remove it: nothing works on it (no job queued or running, no import).</summary>
    public static bool MayDelete(WallCaptureStatus status) =>
        status is WallCaptureStatus.Received or WallCaptureStatus.Imported or WallCaptureStatus.ProcessingFailed;

    /// <summary>A job or an import works on it.</summary>
    public static bool IsBusy(WallCaptureStatus status) =>
        status is WallCaptureStatus.ProcessingQueued or WallCaptureStatus.Processing or WallCaptureStatus.Importing;

    /// <summary>The line the wall's scan list shows for the state when the scan has no stage text of its own.</summary>
    public static string Label(WallCaptureStatus status) => status switch
    {
        WallCaptureStatus.Received => WallScanService.ReceivedStage,
        WallCaptureStatus.ProcessingQueued => "Waiting to be processed",
        WallCaptureStatus.Processing => "Processing",
        WallCaptureStatus.Importing => "Preparing the update",
        WallCaptureStatus.Imported => "Update ready for review",
        WallCaptureStatus.ProcessingFailed => "Processing failed",
        WallCaptureStatus.ModelProposed => Processing.ScanResultImporter.ProposedStage,
        _ => "Uploading",
    };
}
