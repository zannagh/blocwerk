// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Capture.Scan.Progress;

namespace Blocwerk.Web.Components.Shared;

/// <summary>The words of the wall page's line about a 3D scan (<see cref="ScanStatusLine"/>).</summary>
internal static class ScanStatusWords
{
    /// <summary>Whether something works on the scan by itself, or will as soon as a computer is free.</summary>
    public static bool IsBusy(ScanProgressStep step) =>
        step is ScanProgressStep.Queued or ScanProgressStep.Processing or ScanProgressStep.Importing;

    /// <summary>The line's sentence.</summary>
    public static string Text(ScanProgress scan, bool admin)
    {
        var what = scan.FirstContent ? "The 3D scan of this wall" : "A new 3D scan of this wall";
        return scan.Step switch
        {
            ScanProgressStep.Received => $"{what} is uploaded and waits to be processed.",
            ScanProgressStep.Queued => $"{what} is uploaded. Processing starts as soon as a computer is free…",
            ScanProgressStep.Processing => $"{what} is being processed{Left(scan.SecondsLeft)}…",
            ScanProgressStep.ModelWaits when admin => "The wall's 3D model is ready. Open the Blocwerk app to check it and confirm it.",
            ScanProgressStep.ModelWaits => "The wall's 3D model is ready and waits for an admin to confirm it.",
            ScanProgressStep.Importing when scan.FirstContent => "Putting the photos on the wall and finding its holds…",
            ScanProgressStep.Importing => "Comparing the scan's photos with the wall…",
            ScanProgressStep.ReviewWaits => "The holds are found. An admin checks them, then the wall opens.",
            _ => Failed(what, scan.Reason),
        };
    }

    private static string Left(double? seconds) => seconds is { } s ? $", about {JobProgressList.Duration(s)} left" : string.Empty;

    private static string Failed(string what, string? reason) =>
        string.IsNullOrWhiteSpace(reason) ? $"{what} could not be used yet." : $"{what} could not be used yet: {reason.TrimEnd('.')}.";
}
