// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

using System.Text.Json.Serialization;

namespace Blocwerk.Core.Runners;

/// <summary>Why <see cref="ScanRunnerState.None"/>: no runner can take the scan now.</summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ScanRunnerNoneReason
{
    /// <summary>No runner that processes scans is online (or there is none at all).</summary>
    NoRunner,

    /// <summary>Runners that could take it are online, but their owners paused them.</summary>
    Paused,

    /// <summary>A create scan (the wall has no model): runners process scans, but none makes a wall's first model.</summary>
    NoCreateRunner,
}
