// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json.Serialization;

namespace Blocwerk.Core.Runners;

/// <summary>Whether a runner can take a wall's scan now (<see cref="ScanRunnerAvailability"/>).</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ScanRunnerState
{
    /// <summary>An able, unpaused runner of the wall or the installation was seen in the online window.</summary>
    Online,

    /// <summary>Able runners are online but each is busy with another job; the scan starts when one is done.</summary>
    Busy,

    /// <summary>
    /// None is online, but the scan computer will be switched on for the job. Never returned yet: waking a runner on demand
    /// does not exist (see <c>GpuJobQueue.ScanRunnerAvailabilityAsync</c> for the place it lights up).
    /// </summary>
    WillWake,

    /// <summary>No runner can take the scan now; the job still waits in the queue (<see cref="ScanRunnerNoneReason"/> says why).</summary>
    None,
}
