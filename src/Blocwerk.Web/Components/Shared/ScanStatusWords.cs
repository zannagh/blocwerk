// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.Scan.Processing;
using Blocwerk.Core.Capture.Scan.Progress;

namespace Blocwerk.Web.Components.Shared;

/// <summary>The words of the wall page's line about a 3D scan (<see cref="ScanStatusLine"/>).</summary>
internal static class ScanStatusWords
{
    /// <summary>Whether something works on the scan by itself, or will as soon as a computer is free.</summary>
    public static bool IsBusy(ScanProgressStep step) =>
        step is ScanProgressStep.Queued or ScanProgressStep.Processing or ScanProgressStep.Importing;

    /// <summary>Whether the scan stopped, so that nothing goes on without a person.</summary>
    public static bool IsStopped(ScanProgressStep step) => step >= ScanProgressStep.Failed;

    /// <summary>Whether the scan stopped by itself: an admin who threw it or its 3D model away knows, so that is no alarm.</summary>
    public static bool IsAlarm(ScanProgressStep step) => IsStopped(step) && step is not (ScanProgressStep.StartedAgain or ScanProgressStep.ModelDropped);

    /// <summary>The button that starts the scan, or starts it again.</summary>
    public static string Button(ScanProgressStep step) => step switch
    {
        ScanProgressStep.Received => "Start processing",
        ScanProgressStep.Failed or ScanProgressStep.ModelDropped => "Retry",
        _ => "Process again",
    };

    /// <summary>The line's sentence.</summary>
    public static string Text(ScanProgress scan, bool admin)
    {
        var what = scan.FirstContent ? "The 3D scan of this wall" : "A new 3D scan of this wall";

        // No button is there then, at any step: say why, not what to press.
        if (scan is { ScanAgain: true, Reason: WallScanProcessService.RawGoneRefusal })
        {
            return $"{what} cannot be processed again. {scan.Reason}";
        }

        return scan.Step switch
        {
            ScanProgressStep.Received => $"{what} is uploaded and waits to be processed.",
            ScanProgressStep.Queued => $"{what} is uploaded. Processing starts as soon as a computer is free…",
            ScanProgressStep.Processing => $"{what} is being processed{Left(scan.SecondsLeft)}…",
            ScanProgressStep.ModelWaits when admin => "The wall's 3D model is ready. Check it and confirm it.",
            ScanProgressStep.ModelWaits => "The wall's 3D model is ready and waits for an admin to confirm it.",
            ScanProgressStep.Importing when scan.FirstContent => "Putting the photos on the wall and finding its holds…",
            ScanProgressStep.Importing => "Comparing the scan's photos with the wall…",
            ScanProgressStep.ReviewWaits => "The holds are found. An admin checks them, then the wall opens.",
            ScanProgressStep.UpdateFailed => Because(
                scan.FirstContent ? $"{what} is processed, but its photos and holds could not be put on the wall" : $"{what} is processed, but the wall could not be updated from it",
                scan.Reason),
            ScanProgressStep.NotChecked => $"Nobody checked the holds found by the 3D scan for a day, so they were discarded and the wall is still empty. {Again(admin)}",
            ScanProgressStep.UpdateDiscarded => $"The holds found by the 3D scan were discarded, so the wall is still empty. {Again(admin)}",
            ScanProgressStep.StartedAgain when admin => "This wall was started again and is empty. Process its 3D scan once more, or upload a new one.",
            ScanProgressStep.StartedAgain => "This wall was started again and is empty. It waits for an admin to put a 3D scan on it.",
            ScanProgressStep.ModelDropped when admin => "The scan's 3D model was dropped. Retry brings it back, or scan the wall again.",
            ScanProgressStep.ModelDropped => "The scan's 3D model was dropped. An admin can bring it back.",
            _ => Because($"{what} could not be used yet", scan.Reason),
        };
    }

    private static string Left(double? seconds) => seconds is { } s ? $", about {JobProgressList.Duration(s)} left" : string.Empty;

    private static string Again(bool admin) => admin ? "Process the scan again to find them once more." : "An admin can process the scan again.";

    private static string Because(string what, string? reason) =>
        string.IsNullOrWhiteSpace(reason) ? $"{what}." : $"{what}: {reason.TrimEnd('.')}.";
}
