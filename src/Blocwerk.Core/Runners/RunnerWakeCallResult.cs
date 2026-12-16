// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Core.Runners;

/// <summary>How the wake hook answered one call (<see cref="RunnerWakeHook"/>).</summary>
public enum RunnerWakeCallResult
{
    /// <summary>A 2xx: the hook took the call.</summary>
    Accepted,

    /// <summary>A network error, a timeout or a 5xx: worth another try.</summary>
    Retry,

    /// <summary>A 4xx (or any other answer): another try would get the same.</summary>
    Refused,
}
