// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Runners;

/// <summary>
/// Why a runner gave a job back, in our own words for the wall's pages. A runner's own reason is the text of an error or a
/// line of a tool's log, with paths, ids and program names: it goes to the log and the runner overview, never onto the job.
/// </summary>
public static class RunnerFailureWords
{
    public const string TooFewPositions = "too little of the wall could be followed in the scan's video. Scan the wall once more, slowly and with all of it in view";

    public const string NoClearWall = "no single wall could be made out in the scan. Scan the wall once more, with all of it in view";

    public const string DoesNotFit = "the scan does not fit the wall's 3D model. Scan the wall once more, with all of it in view";

    public const string PhotoNotPlaced = "one of the photos could not be placed on the scan. Process it again with other photos";

    /// <summary>What to do about a scan that failed for a reason outside the scan: the button beside the sentence.</summary>
    public const string Retry = "Retry processes the scan again";

    public const string FileMissing = "a file of the scan is missing on the server. Upload the scan again";

    public const string ScanRemoved = "the scan was removed from the server. Upload a new one";

    public const string Paused = "the 3D runner was paused";

    public const string ShutDown = "the 3D runner shut down";

    public const string Unreachable = "the 3D runner lost its connection to the server";

    public const string NoAnswer = "the 3D runner stopped responding";

    public const string Recognition = "the runner stopped with an error while it looked at a photo";

    /// <summary>
    /// No fault of the runner: an update goes on without links between these photos' panels. The matcher reads it from the job
    /// (<c>QueuedHoldOverlapMatcher.NotAligned</c>), by this constant, so the words may change.
    /// </summary>
    public const string PhotosDoNotLineUp = "the two photos do not line up";

    /// <summary>The matcher's own words for it, also on jobs that failed before <see cref="PhotosDoNotLineUp"/>; pinned by NotAlignedWordingTests.</summary>
    internal const string MatcherNotAligned = "Coarse homography failed";

    /// <summary>Whether a scan with this error can only be replaced: processing the same files again ends the same way.</summary>
    /// <param name="error">The scan's error, as one of the sentences here.</param>
    /// <returns>True when another scan is needed.</returns>
    public static bool NeedsAnotherScan(string? error) =>
        error is TooFewPositions or NoClearWall or DoesNotFit or FileMissing or ScanRemoved;

    /// <summary>The sentence for a job of <paramref name="kind"/>; the runner's reason only says which of ours fits a scan.</summary>
    public static string For(GpuJobKind kind, RunnerFailure failure, bool paused) => Choose(kind, failure, paused).Words;

    /// <summary>The sentence for a recognition job.</summary>
    public static string ForRecognition(RunnerFailure failure) =>
        failure.Shutdown ? ShutDown
        : failure.Reason?.Contains(MatcherNotAligned, StringComparison.Ordinal) == true ? PhotosDoNotLineUp
        : Recognition;

    /// <summary><see cref="For"/>, and whether the sentence says already what to do about the scan.</summary>
    internal static (string Words, bool SaysWhatToDo) Choose(GpuJobKind kind, RunnerFailure failure, bool paused) =>
        paused ? (Paused, false)
        : failure.Shutdown ? (ShutDown, false)
        : failure.Unreachable ? (Unreachable, false)
        : kind == GpuJobKind.ProcessScan && ForScan(failure) is { } scan ? (scan, true)
        : ($"the 3D runner stopped with an error while it {Work(kind)}", false);

    /// <summary>
    /// The scan pipeline starts its reason with the stage that failed ("sfm: ..."). What another try cannot fix is the
    /// scan's; a photo that finds no place is told apart from a broken tool by the pipeline's two texts for it.
    /// </summary>
    private static string? ForScan(RunnerFailure failure)
    {
        var reason = failure.Reason ?? string.Empty;
        var stage = reason.Split(':', 2)[0].Trim();
        if (stage == "photos" && (reason.Contains("PnP failed", StringComparison.Ordinal) || reason.Contains("photo-mesh correspondences", StringComparison.Ordinal)))
        {
            return PhotoNotPlaced;
        }

        if (failure.Retryable)
        {
            return null;
        }

        return stage switch
        {
            "sfm" or "poses" => TooFewPositions,
            "facets" => NoClearWall,
            "place" => DoesNotFit,
            _ => null, // Not a stage we know, so nobody can say that it is the scan.
        };
    }

    private static string Work(GpuJobKind kind) => kind switch
    {
        GpuJobKind.Textures => "rendered the wall's textures",
        GpuJobKind.DetectHolds => "looked for holds in the photos",
        GpuJobKind.RegisterPanels => "placed the panel photos",
        GpuJobKind.SplatPrepare => "prepared the photos",
        GpuJobKind.SplatFinish => "finished the 3D view",
        GpuJobKind.ProcessScan => "processed the scan",
        _ => "trained the 3D view",
    };
}
