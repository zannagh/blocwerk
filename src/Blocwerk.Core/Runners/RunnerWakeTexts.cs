// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Runners;

/// <summary>What a scan's waiting line and the runner overview say about the wake of the scan computer.</summary>
public static class RunnerWakeTexts
{
    /// <summary>Shown to site admins when waking failed <see cref="RunnerWakeStatus.FailuresShown"/> times in a row or more.</summary>
    public const string KeepsFailing =
        "The scan computer did not start the last {0} times this server tried to switch it on. Check that it can be switched on and that its runner starts.";

    /// <summary>
    /// The waiting line for <paramref name="status"/> at <paramref name="now"/>: the computer is starting (for how long), or it
    /// did not start (and when it is tried again). Times are relative: the line is shown in every reader's time zone.
    /// </summary>
    public static string WaitingLine(RunnerWakeStatus status, DateTimeOffset now) => status.Phase switch
    {
        RunnerWakePhase.CoolingDown => $"The scan computer did not start; trying again in {Minutes(status.Until!.Value - now, up: true)}.",
        _ when status.Since is { } since && now - since >= TimeSpan.FromMinutes(1) => $"Starting the scan computer (for {Minutes(now - since, up: false)})…",
        _ => "Starting the scan computer…",
    };

    /// <summary>The admin warning for <paramref name="status"/>, or null when waking does not keep failing.</summary>
    public static string? AdminWarning(RunnerWakeStatus status) =>
        status.KeepsFailing ? string.Format(System.Globalization.CultureInfo.InvariantCulture, KeepsFailing, status.Failures) : null;

    private static string Minutes(TimeSpan span, bool up)
    {
        var minutes = Math.Max(1, (int)(up ? Math.Ceiling(span.TotalMinutes) : Math.Floor(span.TotalMinutes)));
        return minutes == 1 ? "1 minute" : $"{minutes} minutes";
    }
}
