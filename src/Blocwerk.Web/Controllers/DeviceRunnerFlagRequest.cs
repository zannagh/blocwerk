// Copyright (c) 2026, zannagh. All rights reserved.
// See License in the project root for license information.

namespace Blocwerk.Web.Controllers;

/// <summary>The body of the runner switches: approval for a wall, shared, serves a wall.</summary>
public sealed class DeviceRunnerFlagRequest
{
    /// <summary>The switch's new state; required.</summary>
    public bool? Value { get; set; }
}
