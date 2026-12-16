// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Runners;

/// <summary>Where the wake of the installation's scan computer stands, for the waiting line, the notice and the admin page.</summary>
/// <param name="Phase">The phase.</param>
/// <param name="Since">When the wake in progress was asked for (<see cref="RunnerWakePhase.Waking"/>), or when the last one failed (<see cref="RunnerWakePhase.CoolingDown"/>).</param>
/// <param name="Until">When the cool-down ends (<see cref="RunnerWakePhase.CoolingDown"/>).</param>
/// <param name="Failures">Failed wakes in a row.</param>
public sealed record RunnerWakeStatus(RunnerWakePhase Phase, DateTimeOffset? Since = null, DateTimeOffset? Until = null, int Failures = 0)
{
    /// <summary>Waking is off.</summary>
    public static readonly RunnerWakeStatus Off = new(RunnerWakePhase.Off);

    /// <summary>Failed wakes in a row from which site admins are told.</summary>
    public const int FailuresShown = 2;

    /// <summary>Whether a wake is (or may be) made for a job that waits.</summary>
    public bool WillWake => Phase is RunnerWakePhase.Ready or RunnerWakePhase.Waking;

    /// <summary>Whether site admins should see that waking keeps failing.</summary>
    public bool KeepsFailing => Failures >= FailuresShown;
}
