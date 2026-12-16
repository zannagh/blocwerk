// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using Blocwerk.Core.Entities;

namespace Blocwerk.Core.Runners;

/// <summary>
/// Whether a runner can process a wall's scan now, in the words the "Process this scan" dialog, the API and the job's
/// waiting line share. Never blocks starting: the job waits in the queue until a runner comes online.
/// </summary>
/// <param name="State">The state.</param>
/// <param name="Reason">Why <see cref="ScanRunnerState.None"/>; null for the other states.</param>
/// <param name="Message">One plain sentence; null when a runner is online (nothing to tell).</param>
/// <param name="LastSeenAt">When a runner that could take the scan last called, or null.</param>
public sealed record ScanRunnerAvailability(ScanRunnerState State, ScanRunnerNoneReason? Reason, string? Message, DateTimeOffset? LastSeenAt)
{
    /// <summary>Told when no scan computer is online (the wall's own or the installation's).</summary>
    public const string NoRunnerText = "No scan computer is online right now. The scan waits in the queue and starts when one comes online.";

    /// <summary>Told when the runners that could take the scan are paused.</summary>
    public const string PausedText = "The scan computers are paused right now. The scan waits in the queue and starts when one is resumed.";

    /// <summary>Told when no runner can make a wall's first 3D model.</summary>
    public const string NoCreateRunnerText = "No scan computer can make a wall's first 3D model yet. The scan waits in the queue until one can.";

    /// <summary>Told when every able scan computer that is online has another job.</summary>
    public const string BusyText = "The scan computer is busy with another job. Your scan starts when it is done.";

    /// <summary>Told when the scan computer is off and will be switched on for the job.</summary>
    public const string WillWakeText = "The scan computer is off. It will be switched on; processing usually starts within a few minutes.";

    /// <summary>A runner is online: nothing to tell.</summary>
    public static ScanRunnerAvailability Online(DateTimeOffset? lastSeenAt) => new(ScanRunnerState.Online, null, null, lastSeenAt);

    /// <summary>Every able runner online is busy with another job.</summary>
    public static ScanRunnerAvailability Busy(DateTimeOffset? lastSeenAt) => new(ScanRunnerState.Busy, null, BusyText, lastSeenAt);

    /// <summary>No runner can take the scan now.</summary>
    public static ScanRunnerAvailability None(ScanRunnerNoneReason reason, DateTimeOffset? lastSeenAt) => new(
        ScanRunnerState.None,
        reason,
        reason switch
        {
            ScanRunnerNoneReason.Paused => PausedText,
            ScanRunnerNoneReason.NoCreateRunner => NoCreateRunnerText,
            _ => NoRunnerText,
        },
        lastSeenAt);

    /// <summary>The scan computer is off and will be woken. Nothing returns this until waking exists.</summary>
    public static ScanRunnerAvailability WillWake(DateTimeOffset? lastSeenAt) => new(ScanRunnerState.WillWake, null, WillWakeText, lastSeenAt);

    /// <summary>
    /// The state for the runners of a wall's scans (its own and the installation's): <see cref="ScanRunnerState.Online"/>
    /// when an able, unpaused, idle one was seen since <paramref name="onlineSince"/>; <see cref="ScanRunnerState.Busy"/> when those are all busy; else <see cref="ScanRunnerState.None"/>,
    /// because the online ones are paused, because for a create scan none can make a first model, or because none is online.
    /// </summary>
    internal static ScanRunnerAvailability Evaluate(IReadOnlyCollection<ScanRunnerFacts> runners, bool isCreate, DateTimeOffset onlineSince)
    {
        var able = runners.Where(r => RunnerCapabilities.Allows(r.Capabilities, GpuJobKind.ProcessScan)
                                      && (!isCreate || RunnerCapabilities.Has(r.Capabilities, RunnerCapabilities.ProcessScanCreate))).ToList();
        var lastSeen = able.Max(r => r.LastSeenAt);
        var online = able.Where(r => r.LastSeenAt >= onlineSince).ToList();
        var unpaused = online.Where(r => !r.Paused).ToList();
        if (unpaused.Any(r => !r.Busy))
        {
            return Online(lastSeen);
        }

        if (unpaused.Count > 0)
        {
            return Busy(lastSeen);
        }

        if (online.Count > 0)
        {
            return None(ScanRunnerNoneReason.Paused, lastSeen);
        }

        var reason = isCreate && able.Count == 0 && runners.Any(r => RunnerCapabilities.Allows(r.Capabilities, GpuJobKind.ProcessScan))
            ? ScanRunnerNoneReason.NoCreateRunner
            : ScanRunnerNoneReason.NoRunner;
        return None(reason, lastSeen);
    }
}
