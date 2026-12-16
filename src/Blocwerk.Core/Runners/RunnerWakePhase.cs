// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Runners;

/// <summary>Where the wake of the installation's scan computer stands (<see cref="RunnerWakeStatus"/>).</summary>
public enum RunnerWakePhase
{
    /// <summary>Waking is off on this server: nothing is woken or released.</summary>
    Off,

    /// <summary>A wake may be made when a job needs one.</summary>
    Ready,

    /// <summary>A wake was asked for; no runner has called since.</summary>
    Waking,

    /// <summary>The last wake failed; no new one before the cool-down ends.</summary>
    CoolingDown,
}
